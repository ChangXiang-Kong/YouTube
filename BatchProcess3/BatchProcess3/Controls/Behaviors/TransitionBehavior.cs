using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;

namespace BatchProcess3.Controls.Behaviors;

/// <summary>
/// https://chatgpt.com/c/6b1915d9-e8f0-83e8-affe-259eedf2656b
/// 通用的附加属性，支持：
/// - 是否启用过渡动画。
/// - 指定动画属性。
/// - 指定动画持续时间。
/// - 自动管理 Transitions 集合。
/// 这里有一个需要特别说明的地方：DoubleTransition 只适用于值类型为 double 的 Avalonia 属性，例如 Opacity、Width、Height 等。不能拿它直接处理颜色、位置对象等其他类型的属性。
/// 
/// 附加属性版本也应该像 Behavior 版本一样，保留原有动画并进行合并，而不是直接覆盖 control.Transitions。
/// 如果附加属性被关闭，或者动画参数发生变化，应该只移除自己添加的动画，不能误删其他代码或 Style 提供的动画。
/// 改进附加属性版本核心思路：
///     1. 启用时，记录控件原来的 Transitions。
///     2. 创建自己的 DoubleTransition。
///     3. 将原有动画与新增动画合并。
///     4. 修改 Duration 或 Property 时，重新构建集合。
///     5. 禁用时，恢复原来的动画集合。
/// <code>
/// 示例：
///     // 方式二：添加附加行为
///     <Grid behavior:TransitionBehavior.IsEnabled="True"
///           behavior:TransitionBehavior.Property="{x:Static ava:Visual.OpacityProperty}"
///           behavior:TransitionBehavior.Duration="0:0:0.1" 
///           IsVisible="{Binding IsOpen, ElementName=Root}"
///           Opacity="{Binding IsOpen, ElementName=Root}">
///     // 方式一：设置 Style
///         <Grid.Styles>
///           <Style Selector="Grid">
///             <Setter Property="Transitions">
///               <Transitions>
///                 <DoubleTransition Property="Opacity" Duration="0:0:0.1" />
///               </Transitions>
///             </Setter>
///           </Style>
///         </Grid.Styles>
///     </Grid>
/// </code>
/// </summary>
public class TransitionBehavior
{
    static TransitionBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>(OnPropertyChanged);
        DurationProperty.Changed.AddClassHandler<Control>(OnPropertyChanged);
        PropertyProperty.Changed.AddClassHandler<Control>(OnPropertyChanged);
    }
    
    private static readonly ConditionalWeakTable<Control, TransitionState> States = new();

    /// <summary> 是否启用过渡动画 </summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty = AvaloniaProperty.RegisterAttached<TransitionBehavior, Control, bool>("IsEnabled");

    /// <summary> 要执行动画的属性 </summary>
    public static readonly AttachedProperty<AvaloniaProperty?> PropertyProperty = AvaloniaProperty.RegisterAttached<TransitionBehavior, Control, AvaloniaProperty?>("Property");

    /// <summary> 动画持续时间 </summary>
    public static readonly AttachedProperty<TimeSpan> DurationProperty = AvaloniaProperty.RegisterAttached<TransitionBehavior, Control, TimeSpan>("Duration", TimeSpan.FromMilliseconds(100));

    public static bool GetIsEnabled(Control control) => control.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(Control control, bool value) => control.SetValue(IsEnabledProperty, value);

    public static AvaloniaProperty? GetProperty(Control control) => control.GetValue(PropertyProperty);
    public static void SetProperty(Control control, AvaloniaProperty? value) => control.SetValue(PropertyProperty, value);

    public static TimeSpan GetDuration(Control control) => control.GetValue(DurationProperty);
    public static void SetDuration(Control control, TimeSpan value) => control.SetValue(DurationProperty, value);
    
    private static void OnPropertyChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsEnabledProperty)
        {
            if (GetIsEnabled(control))
                Attach(control);
            else
                Detach(control);

            return;
        }

        if (GetIsEnabled(control))
            UpdateTransitions(control);
    }

    private static void Attach(Control control)
    {
        if (States.TryGetValue(control, out _))
            return;

        var state = new TransitionState
        {
            OriginalTransitions = control.Transitions
        };

        States.Add(control, state);

        UpdateTransitions(control);
    }

    private static void UpdateTransitions(Control control)
    {
        if (!States.TryGetValue(control, out var state))
            return;

        var property = GetProperty(control);
        if (property is null)
            return;

        var transitions = new Transitions();
        
        // 因为 Avalonia 中 ITransition.Property 是 internal 属性，外部程序集无法访问它。因此下面这种写法会编译报错：Cannot access internal property 'Property' here
        //     if (transition.Property == property) continue;
        // 不要尝试从原有 Transitions 中筛选同一个属性的动画，而是保留原有动画，并直接追加自己的动画。
        // 保留原有动画，但避免重复添加本行为管理的属性。
        // 不过需要注意两个问题：
        // 1. 如果原有集合已经包含相同属性的动画，就会出现重复配置，最终效果可能不符合预期。
        // 2. 这仍然是基于原集合创建新集合并赋值给 control.Transitions，并不是真正意义上的动态合并；原有动画集合后续发生变化时，这里不会自动同步。
        if (state.OriginalTransitions is not null)
        {
            foreach (var transition in state.OriginalTransitions)
            {
                transitions.Add(transition);
            }
        }

        // 追加自己的动画
        transitions.Add(new DoubleTransition
        {
            Property = property,
            Duration = GetDuration(control)
        });

        control.Transitions = transitions;
    }

    private static void Detach(Control control)
    {
        if (!States.TryGetValue(control, out var state))
            return;

        control.Transitions = state.OriginalTransitions;

        States.Remove(control);
    }

    private sealed class TransitionState
    {
        public Transitions? OriginalTransitions { get; init; }
    }
    
}