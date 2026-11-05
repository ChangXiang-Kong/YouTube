using Avalonia.Controls;
using Avalonia.Controls.Templates;
using BatchProcess3.ViewModels;
using BatchProcess3.Views;
using System;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using BatchProcess3.Tools.Dialog;
using BatchProcess3.Tools.Helper;

namespace BatchProcess3;

public class ViewLocator : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (App.Current == null)
            throw new InvalidOperationException("App.Current 为 null，请确保在应用程序启动后调用此方法");
        if (data is null)
            return null;

        // 获取 ViewModel 对应 View 的完整类型名
        var type = data.GetType();
        // 若注册了依赖
        if (App.ViewModelMappings.TryGetValue(type, out var viewType))
        {
            // 根据 viewType 类型创建 View
            var control = (Control)Activator.CreateInstance(viewType.ViewType)!;
            control.DataContext = data;
            return control;
        }
        
        // 若未注册依赖，显示
        return TryGetErrorViewControl(type);
    }

    public bool Match(object? data)
    {
        // return data is ViewModelBase;
        return data is PageViewModel or DialogViewModel;
    }

    private static Control TryGetErrorViewControl(Type type)
    {
        var assembly = Assembly.GetExecutingAssembly();     // 获取当前应用程序的程序集
        var projName = assembly.GetName().Name;             // 或者 var projName = assembly.FullName;
        var errorViewName = $"{projName}.Views.{nameof(ErrorView)}";
        var errorViewType = Type.GetType(errorViewName);
        var msg = @$"Type Not Found in ViewLocator:
{type}
Possible reasons: 
• This type has not been registered in DI.";
            
        // 若找到 ErrorView
        if (errorViewType is not null)
        {
            // 通过 ErrorView 显示提示信息
            var controlErrorView = (Control)Activator.CreateInstance(errorViewType)!;
            controlErrorView.DataContext = new ErrorViewModel()
            {
                Message = msg,
                StackTrace = "",
            };
            return controlErrorView;
        }
        
        // 若未找到 ErrorView，自绘一个 Border Control 显示提示信息
        Debug.WriteLine($"===== Not Found: {errorViewName}");
            
        Border border = new Border()
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Orange,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
        };
        StackPanel stackPanel = new StackPanel()
        {
            Margin = new Thickness(20, 20),
            Spacing = 10,
        };
        
        TextBlock title = new TextBlock()
        {
            Text = "An Error Has Occurred", 
            FontSize = 16,
            Foreground = Brushes.Red,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        TextBlock message = new TextBlock()
        {
            Text = msg,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 20,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Button buttonReport = new Button()
        {
            Content = "Report",
            Width = 120,
            Height = 40,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            CornerRadius = new  CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttonReport.Click += (s, e) =>
        {
            var topLevel = ResourceHelper.GetDefaultTopLevel();
            if (topLevel == null)
                return;

            ((MainViewModel)topLevel.DataContext).Dialog.IsDialogOpen = false;
        };

        stackPanel.Children.Add(title);
        stackPanel.Children.Add(message);
        stackPanel.Children.Add(buttonReport);
        border.Child = stackPanel;
        
        return border;
    }
}
