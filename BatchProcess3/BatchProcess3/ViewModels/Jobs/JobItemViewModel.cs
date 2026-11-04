using System;
using System.Collections.ObjectModel;
using BatchProcess3.Core.Jobs;
using BatchProcess3.Data;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BatchProcess3.ViewModels.Jobs;

public partial class JobItemViewModel : ViewModelBase
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private int _totalFiles;
    [ObservableProperty] private int _completedFiles;
    [ObservableProperty] private JobStatus _status;
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private int _sortIndex;
    [ObservableProperty] private long _elapsedMs;
    [ObservableProperty] private ObservableCollection<JobStepDetail> _steps = [];
    [ObservableProperty] private ObservableCollection<string> _errors = [];

    /// <summary>
    /// The job ID used to poll for progress from the host
    /// </summary>
    public string JobId { get; set; } = "";

    public string ElapsedText
    {
        get
        {
            var ts = TimeSpan.FromMilliseconds(ElapsedMs);
            return ts.TotalMinutes >= 1 ? $"{ts.Minutes}m {ts.Seconds}s" : $"{ts.TotalSeconds:0.0}s";
        }
    }

    partial void OnElapsedMsChanged(long value) => OnPropertyChanged(nameof(ElapsedText));

    public double ProgressPercentage => TotalFiles > 0 ? (double)CompletedFiles / TotalFiles * 100 : 0;
    public double ProgressFraction => TotalFiles > 0 ? (double)CompletedFiles / TotalFiles : 0;
    public string ProgressText => $"{CompletedFiles} / {TotalFiles} files  ·  {ProgressPercentage:0}%";
    public string StatusText => Status switch
    {
        JobStatus.Running => "Running",
        JobStatus.Success => "Success",
        JobStatus.Failed => "Failed",
        JobStatus.Paused => "Paused",
        _ => "Unknown"
    };

    partial void OnCompletedFilesChanged(int value)
    {
        OnPropertyChanged(nameof(ProgressPercentage));
        OnPropertyChanged(nameof(ProgressFraction));
        OnPropertyChanged(nameof(ProgressText));
    }

    partial void OnTotalFilesChanged(int value)
    {
        OnPropertyChanged(nameof(ProgressPercentage));
        OnPropertyChanged(nameof(ProgressFraction));
        OnPropertyChanged(nameof(ProgressText));
    }

    partial void OnStatusChanged(JobStatus value)
    {
        OnPropertyChanged(nameof(StatusText));
    }
}
