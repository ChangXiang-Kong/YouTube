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
/// 将 IsDragHandle 设置为 true，即可使控件成为 Dialog 拖动句柄。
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
        IsDragHandleProperty.Changed.AddClassHandler<Control>(OnIsDragHandleChanged);
    }
    
    // 每个拖动句柄对应独立的拖动状态。
    private static readonly ConditionalWeakTable<Control, DragState> States = new();
    
    public static readonly AttachedProperty<bool> IsDragHandleProperty = AvaloniaProperty.RegisterAttached<DialogDragBehavior, Control, bool>("IsDragHandle");

    public static bool GetIsDragHandle(Control element)
        => element.GetValue(IsDragHandleProperty);

    public static void SetIsDragHandle(Control element, bool value)
        => element.SetValue(IsDragHandleProperty, value);

    private static void OnIsDragHandleChanged(Control control, AvaloniaPropertyChangedEventArgs e)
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

        
    // 这里有几个关键点：
    // - RoutingStrategies.Bubble：监听 Dialog 子控件冒泡上来的事件。
    // - handledEventsToo = true：即使子控件已经处理了事件（子控件将事件标记为 Handled ），Host 仍然可以识别拖动句柄。
    // - e.Pointer.Capture(this)：拖动过程中即使鼠标离开标题栏，也不会中断。
    // - IsDragHandle()：只认带有指定 Class 的控件，不关心 Dialog 的具体类型。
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

        if (!GetIsDragHandle(handle))
            return;

        // 只响应左键。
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
        // 捕获指针，保证拖出标题栏后仍然能继续拖动。
        // e.Pointer.Capture(this)：拖动过程中即使鼠标离开标题栏，也不会中断。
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

        host.SetDialogPosition(state.StartX + delta.X, state.StartY + delta.Y);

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
        if (sender is not Control handle || !States.TryGetValue(handle, out var state))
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

        /*
            这个 for 循环主要是在做一件事：
                从鼠标实际点击的控件开始，沿着 Avalonia 的视觉树（Visual Tree）向上查找，一直查到拖动句柄。如果中途遇到了按钮、文本框等交互控件，就认为这次点击不应该触发拖动。
            C# 的 for 循环结构是：
                for (初始化; 循环条件; 每次循环后的操作)
                {
                    // 循环体
                }
            第一部分：初始化
                Visual? current = visual;
                    创建一个变量 current，初始值就是鼠标实际点击的控件。
                假设点击的是 TextBlock：
                    Border (handle)
                      └── StackPanel
                            ├── PathIcon
                            ├── TextBlock  <-- 鼠标点击这里
                            └── Button
                那么：current = TextBlock;
            第二部分：循环条件
                current is not null && !ReferenceEquals(current, handle)
                    判断一：current is not null
                        表示当前控件不能是 null。
                        因为我们沿着视觉树向上查找，最终可能到达根节点，再往上就没有父节点了。
                    判断二：!ReferenceEquals(current, handle)
                        表示当前控件不能是拖动句柄本身。
                        ReferenceEquals() 用来判断两个变量是否引用同一个对象。
                        这里的 ! 表示取反。表示 current 和 handle 不是同一个对象
                    为什么不检查拖动句柄本身？
                        因为我们只想检查拖动句柄内部的控件，不希望把拖动句柄自身误判为交互控件。
            第三部分：每次循环后的操作
                current = current.GetVisualParent()
                    这是整个循环最关键的地方。
                    GetVisualParent() 用来获取当前控件在视觉树中的直接父级。
                    例如：
                        Border (handle)
                          └── StackPanel
                                ├── PathIcon
                                ├── TextBlock  <-- 点击这里
                                └── Button
                    点击 TextBlock 时，执行过程是：
                    第 1 次循环                                     当前节点
                    TextBlock
                    检查：不是 Button、TextBox、ComboBox、Slider
                    第 2 次循环                                     向上一级
                    StackPanel
                    检查：不是交互控件
                    第 3 次循环                                     停止
                    Border（handle）
                    已经到达拖动句柄，不再继续检查。
                    
                    最终返回 false，允许拖动。
                    
            最后记住一个核心概念：source 是鼠标点击的控件，而 GetVisualParent() 是沿着视觉树逐级向上找父控件。
            这个循环就是在检查从点击位置到拖动句柄之间，有没有不应该触发拖动的交互控件。
         */
        for (Visual? current = visual;
             current is not null && !ReferenceEquals(current, handle);
             current = current.GetVisualParent())
        {
            if (current is Button or TextBox or ComboBox or Slider or CheckBox or RadioButton)
                return true;    // 这里的 true 表示：点击位置属于交互控件，不允许启动拖动。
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