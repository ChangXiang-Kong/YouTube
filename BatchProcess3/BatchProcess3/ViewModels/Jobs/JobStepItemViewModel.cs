using CommunityToolkit.Mvvm.ComponentModel;

namespace BatchProcess3.ViewModels.Jobs;

public partial class JobStepItemViewModel : ViewModelBase
{
    [ObservableProperty] private string _fileName = "";
    [ObservableProperty] private string _actionName = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _durationText = "";
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _isFailed;
}