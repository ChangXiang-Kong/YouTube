using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using BatchProcess3.ViewModels.Jobs;
using BatchProcess3.ViewModels.MainMenus;

namespace BatchProcess3.Views.MainMenus;

public partial class JobsPageView : UserControl
{
    public JobsPageView()
    {
        InitializeComponent();
        PointerPressed += OnPointerPressed;
    }
    
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
    }
    
    private void JobRow_OnTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border { DataContext: JobItemViewModel job } &&
            DataContext is JobsPageViewModel vm)
        {
            vm.OpenJobDetailCommand.Execute(job);
        }
    }
    
}