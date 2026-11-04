using Avalonia.Controls;
using Avalonia.Input;
using BatchProcess3.Host.ViewModels;

namespace BatchProcess3.Host.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
    
    private void JobRow_OnTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border { DataContext: HostJobItemViewModel job } &&
            DataContext is MainViewModel vm)
        {
            vm.OpenJobDetailCommand.Execute(job);
        }
    }
    
}