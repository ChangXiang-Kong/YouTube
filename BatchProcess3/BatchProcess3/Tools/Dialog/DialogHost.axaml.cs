using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BatchProcess3.Tools.Dialog;

public partial class DialogHost : UserControl
{
    public DialogHost()
    {
        InitializeComponent();
        
        // 这里有几个关键点：
        // - RoutingStrategies.Bubble：监听 Dialog 子控件冒泡上来的事件。
        // - handledEventsToo = true：即使子控件已经处理了事件（子控件将事件标记为 Handled ），Host 仍然可以识别拖动句柄。
        // - e.Pointer.Capture(this)：拖动过程中即使鼠标离开标题栏，也不会中断。
        // - IsDragHandle()：只认带有指定 Class 的控件，不关心 Dialog 的具体类型。
        
        #region 普通方式（不使用附加行为）
        // 统一监听子控件的指针事件。
        // AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        // AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        // AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        // AddHandler(InputElement.PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
        #endregion 普通方式（不使用附加行为）
        
        this.PropertyChanged += (_, e) =>
        {
            // Dialog 打开时自动居中
            if (e.Property == IsOpenProperty && IsOpen)
            {
                OffsetX = 0;
                OffsetY = 0;
            }
        };
    }
    
    #region StyledProperty
    
    public static readonly StyledProperty<object?> CurrentDialogProperty = AvaloniaProperty.Register<DialogHost, object?>(nameof(CurrentDialog));
    /// <summary> 当前 Dialog </summary>
    public object? CurrentDialog
    {
        get => GetValue(CurrentDialogProperty);
        set => SetValue(CurrentDialogProperty, value);
    }

    public static readonly StyledProperty<bool> IsOpenProperty = AvaloniaProperty.Register<DialogHost, bool>(nameof(IsOpen));
    /// <summary> Dialog 是否打开 </summary>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }
    
    public static readonly StyledProperty<double> OffsetXProperty = AvaloniaProperty.Register<DialogHost, double>(nameof(OffsetX));
    
    public double OffsetX
    {
        get => GetValue(OffsetXProperty);
        set => SetValue(OffsetXProperty, value);
    }

    public static readonly StyledProperty<double> OffsetYProperty = AvaloniaProperty.Register<DialogHost, double>(nameof(OffsetY));
    
    public double OffsetY
    {
        get => GetValue(OffsetYProperty);
        set => SetValue(OffsetYProperty, value);
    }
    
    #endregion StyledProperty
    
    #region 普通方式（不使用附加行为）
    private bool _isDragging;
    private Point _dragStartPoint;
    private double _dragStartX;
    private double _dragStartY;

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsOpen || _isDragging)
            return;

        // 只响应左键。
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // 判断事件源是否位于拖动句柄内部。
        if (!IsDragHandle(e.Source))
            return;

        _dragStartPoint = e.GetPosition(this);
        _dragStartX = OffsetX;
        _dragStartY = OffsetY;

        _isDragging = true;

        // 捕获指针，保证拖出标题栏后仍然能继续拖动。
        // e.Pointer.Capture(this)：拖动过程中即使鼠标离开标题栏，也不会中断。
        e.Pointer.Capture(this);

        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging)
            return;

        var currentPoint = e.GetPosition(this);
        var delta = currentPoint - _dragStartPoint;

        SetDialogPosition(_dragStartX + delta.X, _dragStartY + delta.Y);

        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;

        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isDragging = false;
    }

    /// <summary>
    /// 判断事件源是否位于带有 dialog-drag-handle Class 的控件内部。
    /// </summary>
    private static bool IsDragHandle(object? source)
    {
        if (source is not Visual visual)
            return false;

        // 同时检查事件源本身和它的所有视觉祖先。
        if (visual is Control control && control.Classes.Contains("dialog-drag-handle"))
        {
            return true;
        }

        return visual.GetVisualAncestors()
            .OfType<Control>()
            .Any(x => x.Classes.Contains("dialog-drag-handle"));
    }
    #endregion 普通方式（不使用附加行为）
    
    /// <summary>
    /// 更新 Dialog 的拖动位置，并限制在 Host 的可视区域内。<br/>
    ///     这里的边界计算有一个好处：
    ///     - Dialog 初始位于 Presenter 中央。
    ///     - 左右移动不会让 Dialog 超出 Presenter。
    ///     - 上下移动不会让 Dialog 超出 Presenter。
    ///     - 窗口大小改变后，只要重新调用 SetDialogPosition，就能重新校正。
    ///     
    ///     - Dialog 的最大宽高根据 DialogHost 的实际尺寸约束。
    ///     - Dialog 的居中定位以 DialogHost 为参照。
    ///     - 拖动偏移由 DialogHost 管理，不需要放进 ConfirmDialogViewModel。
    ///     - ConfirmDialogView 通过视觉树找到 DialogHost，更新拖动位置。
    /// </summary>
    public void SetDialogPosition(double x, double y)
    {
        var parentSize = Presenter.Bounds.Size;
        var dialogSize = DialogContent.Bounds.Size;

        if (parentSize.Width <= 0 || parentSize.Height <= 0 ||
            dialogSize.Width <= 0 || dialogSize.Height <= 0)
            return;

        // Dialog 超出 Host 尺寸时，无法保证完整显示，此时保持居中。
        var limitX = Math.Max(0, (parentSize.Width - dialogSize.Width) / 2);
        var limitY = Math.Max(0, (parentSize.Height - dialogSize.Height) / 2);
        
        OffsetX = Math.Clamp(x, -limitX, limitX);
        OffsetY = Math.Clamp(y, -limitY, limitY);
    }
    
}