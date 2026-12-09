using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;

namespace BatchProcess3.Tools.Dialog;

/// <summary>
/// Dialog 拖动附加行为。
/// 将 IsDialogDragHandle 设置为 true，即可使控件成为 Dialog 拖动句柄。
/// https://chatgpt.com/c/6b1915d9-e8f0-83e8-affe-259eedf2656b
/// </summary>
public class DialogDragBehavior : Behavior<Control>
{
    /*
        我建议把它封装成一个真正的 Avalonia 附加行为（Attached Behavior），而不是继续让 DialogHost 逐个监听所有子控件的指针事件。

        这样可以把拖动功能独立成一个类：
        - DialogHost 只负责提供拖动目标和位置约束。
        - DialogDragBehavior 负责识别拖动句柄、捕获指针和计算位移。
        - Dialog 只需要通过 XAML 声明启用拖动，不需要编写任何 C# 拖动代码。
        我比较推荐使用 Attached Property + Routed Events 的方式实现。它不依赖第三方行为库，也不需要给每一种 Dialog 单独写行为类。
        
        这里采用了 ConditionalWeakTable 保存每个拖动句柄的状态，不需要额外创建 ViewModel，也不需要维护全局字典。
        另外，事件直接注册在拖动句柄上，而不是注册在 DialogHost 上。指针按下时捕获到句柄本身，后续移动和释放事件也由它接收。这种方式可以让行为完全独立于 Host 的事件监听逻辑。Avalonia 的指针捕获机制正是为这类拖动交互设计的。
        
        官方参考：
            Avalonia Routed Events - https://docs.avaloniaui.net/docs/events?utm_source=chatgpt.com
            Avalonia Input Events - https://docs.avaloniaui.net/docs/events/input-events?utm_source=chatgpt.com
            Avalonia Pointer Devices - https://github.com/AvaloniaUI/avalonia-docs/blob/main/docs/input-interaction/pointer.md?utm_source=chatgpt.com
        
        有两个细节值得留意
            第一，交互控件尽量不要放在拖动句柄内部。
            虽然代码已经排除了 Button、TextBox、ComboBox 和 Slider，但我仍然建议把关闭按钮、菜单按钮等放在拖动句柄之外。这样不会出现点击按钮和拖动之间的冲突。

            第二，注意触摸设备上的多指操作。
            当前实现面向单指拖动。如果后续要支持多指触摸，可以在 DragState 中记录启动拖动的 IPointer，只允许同一个指针更新位置和结束拖动。
     */
    static DialogDragBehavior()
    {
        IsDialogDragHandleProperty.Changed.AddClassHandler<Control>(OnIsDialogDragHandleChanged);
    }
    
    // 每个拖动句柄对应独立的拖动状态。
    private static readonly ConditionalWeakTable<Control, DragState> States = new();
    
    public static readonly AttachedProperty<bool> IsDialogDragHandleProperty = AvaloniaProperty.RegisterAttached<DialogDragBehavior, Control, bool>("IsDialogDragHandle");

    public static bool GetIsDialogDragHandle(Control element)
        => element.GetValue(IsDialogDragHandleProperty);

    public static void SetIsDialogDragHandle(Control element, bool value)
        => element.SetValue(IsDialogDragHandleProperty, value);

    private static void OnIsDialogDragHandleChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        var enabled = (bool)e.NewValue!;

        if (enabled)
        {
            Attach(control);
        }
        else
        {
            Detach(control);
        }
    }

    private static void Attach(Control control)
    {
        States.GetOrCreateValue(control);

        control.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        control.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        control.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        control.AddHandler(InputElement.PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static void Detach(Control control)
    {
        control.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
        control.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
        control.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
        control.RemoveHandler(InputElement.PointerCaptureLostEvent, OnPointerCaptureLost);
        
        if (States.TryGetValue(control, out var state))
        {
            state.IsDragging = false;
            States.Remove(control);
        }
    }

    private static void OnPointerPressed(object? sender, PointerPressedEventArgs e) {
        if (sender is not Control handle)
            return;

        if (!GetIsDialogDragHandle(handle))
            return;

        if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            return;

        // 不从交互控件内部启动拖动。
        if (IsInteractiveSource(e.Source, handle))
            return;

        var host = handle.FindAncestorOfType<DialogHost>();

        if (host is null || !host.IsOpen)
            return;

        var state = States.GetOrCreateValue(handle);

        if (state.IsDragging)
            return;

        state.Host = host;
        state.StartPoint = e.GetPosition(host);
        state.StartX = host.OffsetX;
        state.StartY = host.OffsetY;
        state.IsDragging = true;

        // 捕获到句柄本身，后续 Move/Released 仍由该句柄接收。
        e.Pointer.Capture(handle);

        e.Handled = true;
    }

    private static void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control handle ||
            !States.TryGetValue(handle, out var state) ||
            !state.IsDragging ||
            state.Host is not { } host)
        {
            return;
        }

        var current = e.GetPosition(host);
        var delta = current - state.StartPoint;

        host.SetDialogPosition(
            state.StartX + delta.X,
            state.StartY + delta.Y);

        e.Handled = true;
    }

    private static void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Control handle ||
            !States.TryGetValue(handle, out var state) ||
            !state.IsDragging)
        {
            return;
        }

        state.IsDragging = false;
        state.Host = null;

        e.Pointer.Capture(null);

        e.Handled = true;
    }

    private static void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (sender is not Control handle ||
            !States.TryGetValue(handle, out var state))
        {
            return;
        }

        state.IsDragging = false;
        state.Host = null;
    }

    /// <summary>
    /// 判断事件源到拖动句柄之间是否经过交互控件。
    /// </summary>
    private static bool IsInteractiveSource(object? source, Control handle)
    {
        if (source is not Visual visual)
            return false;

        for (Visual? current = visual;
             current is not null && !ReferenceEquals(current, handle);
             current = current.GetVisualParent())
        {
            if (current is Button or TextBox or ComboBox or Slider)
                return true;
        }

        return false;
    }

    private sealed class DragState
    {
        public bool IsDragging { get; set; }

        public DialogHost? Host { get; set; }

        public Point StartPoint { get; set; }

        public double StartX { get; set; }

        public double StartY { get; set; }
    }
}