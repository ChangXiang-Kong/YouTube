using Avalonia.Controls;
using BatchProcess3.Data;
using BatchProcess3.Tools.Helper;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchProcess3.ViewModels;

public partial class ErrorViewModel : ViewModelBase
{
    public ErrorViewModel()
    {
        
    }
    
    [ObservableProperty] private string _message = "Unknown Error";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowMoreDetailIsVisible))] 
    private string? _stackTrace = "Unknown error description";
    public bool ShowMoreDetailIsVisible => !string.IsNullOrWhiteSpace(StackTrace);

    [RelayCommand]
    private void ReportError()
    {
        var topLevel = ResourceHelper.GetDefaultTopLevel();
        if (topLevel == null)
            return;

        ((MainViewModel)topLevel.DataContext).Dialog.IsDialogOpen = false;
    }
    
}