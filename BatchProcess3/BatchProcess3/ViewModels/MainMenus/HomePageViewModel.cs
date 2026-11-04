using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BatchProcess3.Core.Jobs;
using BatchProcess3.Core.SolidWorksHost;
using BatchProcess3.Data;
using BatchProcess3.EntityFramework;
using BatchProcess3.EntityFramework.Entities.Actions;
using BatchProcess3.Tools.Actions;
using BatchProcess3.Tools.Dialog;
using BatchProcess3.Tools.Extensions;
using BatchProcess3.Tools.SolidWorks;
using BatchProcess3.ViewModels.Process;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace BatchProcess3.ViewModels.MainMenus;

public partial class HomePageViewModel : PageViewModel
{
    // #region Constructor (视频中的方式)
    //
    // public HomePageViewModel(
    //     MainViewModel mainViewModel,
    //     DialogService dialogService, 
    //     DatabaseService databaseService,
    //     ActionService actionService) : base(ApplicationPageName.Home)
    // {
    //     Initialize(mainViewModel, dialogService, databaseService, actionService);
    // }
    //
    // private void Initialize(
    //     MainViewModel mainViewModel, 
    //     DialogService dialogService, 
    //     DatabaseService databaseService, 
    //     ActionService actionService)
    // {
    //     _mainViewModel = mainViewModel;
    //     _dialogService = dialogService;
    //     _databaseService = databaseService;
    //     _actionService = actionService;
    //
    //     AvailableActionsList = _actionService.GetAvailableActionsList();
    // }
    //
    // // Design-time only
    // // ========== 仅Avalonia设计器使用，禁止DI调用 ==========
    // [Obsolete("Design time only, do NOT use in runtime DI", true)]
    // public HomePageViewModel() : this(new MainViewModel(), new DialogService(() => null), new DatabaseService(new AppDbContext()), new ActionService(new DatabaseService(new AppDbContext())))
    // {
    //     if (!Avalonia.Controls.Design.IsDesignMode) 
    //         throw new InvalidOperationException("Parameterless constructor is only for design time use");
    // }
    //
    // protected override void OnDesignTimeConstructor() => Initialize(new  MainViewModel(), new DialogService(() => null), new DatabaseService(new AppDbContext()), new ActionService(new DatabaseService(new AppDbContext())));
    //
    // #endregion
    
    #region Constructor (自己中的方式)
    
    // ========== DI 运行时使用，标记为DI首选构造 ==========
    [ActivatorUtilitiesConstructor]
    public HomePageViewModel(
        MainViewModel mainViewModel,
        DialogService dialogService,
        // DatabaseService databaseService,
        /*
            参考视频：https://www.youtube.com/watch?v=1beeyuxhg9E&list=PLrW43fNmjaQWwIdZxjZrx5FSXcNzaucOO&index=61    12:10
            注意：由于 HomePageViewModel 是 Singleton，因此所有这些 service 只会注入一次
                 当加载 HomePage 时，Transient 的 DatabaseService 会注入一次，便不会再获取新的数据，因为 DatabaseService 变成了 static 实例，
                 HomePageViewModel 永久持有**同一个 DatabaseService**，生命周期和 HomePageViewModel 单例一样长。
                 如果 DatabaseService 里面有状态、DbContext、连接、缓存，会**长期复用同一个实例，容易有状态污染、DbContext 过期、内存占用问题**。
                 如果希望每次在 HomePageViewModel 里使用都拿到全新的 DatabaseService，不要直接注入服务实例，改为注入 工厂：
                 
                 ✅ 只有你**直接从容器 Resolve<DatabaseService>()**，才会每次拿到新实例：
                     每次调用，都会新建（符合Transient预期）
                     var db1 = serviceProvider.GetRequiredService<DatabaseService>();
                     var db2 = serviceProvider.GetRequiredService<DatabaseService>();
                     db1 != db2

                注册方式	        注入给 Singleton	                        直接 Resolve
                Transient	    仅创建 1 次，随 Singleton 存活	        每次都新建
                Scoped	        注入时报错（禁止 singleton 依赖 scoped）	每个 scope 一个实例
                Singleton	    全局唯一实例	                            全局唯一实例
         */
        DatabaseFactory databaseFactory,
        ActionService actionService,
        BatchProcessClient batchProcessClient) : base(ApplicationPageName.Home)
    {
        _mainViewModel = mainViewModel;
        _dialogService = dialogService;
        _databaseFactory = databaseFactory;
        _actionService = actionService;
        _batchProcessClient = batchProcessClient;
    }
    
    // Design time only
    // ========== 仅Avalonia设计器使用，禁止DI调用 ==========
    [Obsolete("Design time only, do NOT use in runtime DI", true)]
    public HomePageViewModel() : this(new MainViewModel(),
        new DialogService(new Func<TopLevel?>(() => null)),
        new DatabaseFactory(() => new DatabaseService(new AppDbContext())),
        new ActionService(new DatabaseFactory(() => new DatabaseService(new AppDbContext()))),
        new BatchProcessClient())
    {
        if (!Avalonia.Controls.Design.IsDesignMode)
            throw new InvalidOperationException("Parameterless constructor is only for design time use");
        
        _ =InitializeAsync();
    }
    
    #endregion Constructor
    
    #region Members
    
    private readonly MainViewModel _mainViewModel;
    private readonly DialogService _dialogService;
    private readonly DatabaseFactory _databaseFactory;
    private readonly ActionService _actionService;
    private readonly BatchProcessClient _batchProcessClient;
    
    public string? Test { get; set; } = "Test Home";

    public ObservableCollection<ProcessActionViewModel> ProcessActionsList
    {
        get => field;
        set => this.SetAndObserveEverything(ref field, value, [nameof(HasChanged)]);
    // } = [];      // 1、不能使用默认值，因为设置默认值不会触发 SetAndObserveEverything() 方法，导致没有调用内部事件
    }

    [ObservableProperty] private ObservableCollection<ProcessAvailableActionItemViewModel> _availableActionsList;
    
    [ObservableProperty] private ObservableCollection<ProcessViewModel> _processList = [];
    
    [ObservableProperty] private ObservableCollection<SolidWorksFileDetails> _solidWorksFileList = [];
    
    [ObservableProperty] private SolidWorksFileDetails? _selectedSolidWorksFile;

    [ObservableProperty] private bool _quickView = true;
    
    [ObservableProperty] private bool _saveOnClose = true;
    
    #endregion Members

    // 也可以使用 OnViewLoaded() 代替
    [RelayCommand]
    private async Task InitializeAsync()
    {
        /*
            注意：使用 ProcessActionsList ??= []; 而不是 ProcessActionsList = [];
            因为 HomePageViewModel 虽然是 Singleton，但每次 HomePageView 加载时，都会调用 Initialize()
            若使用后者，则每次进入界面时，集合都会被清空
         */
        ProcessActionsList ??= [];    // 2、可以在构造函数中设置一个值，这样就会调用 SetAndObserveEverything() 方法，

        AvailableActionsList = _actionService.GetAvailableActionsList();

        using var dbContext = _databaseFactory.GetDatabaseService();
        ProcessList = new ObservableCollection<ProcessViewModel>(dbContext.GetProcessesList()
            .OrderBy(x => x.JobName)
            .Select(x => x.ToViewModel()));
        
        // Get SolidWorks file list from remote host
        // _batchProcessClient.Connect(dbContext.GetSettings().SolidWorksHost);
        var host = dbContext.GetSettings().SolidWorksHost;
        _batchProcessClient.Connect($"http://{host}:{BatchProcessHostUrls.DefaultPort}");
        await SetSolidWorksFileList();
    }

    private async Task SetSolidWorksFileList()
    {
        SolidWorksFileList = new ObservableCollection<SolidWorksFileDetails>(
            (await _batchProcessClient.GetActiveFileReferencesAsync())
                .OrderByDescending(x => x.IsActiveInSolidWorks)
                .ThenBy(x => x.FileName)
        );
    }

    [RelayCommand]
    private void DeleteAction(ProcessActionViewModel item)
    {
        ProcessActionsList.Remove(item);
    }

    public void InsertAction(ProcessAvailableActionItemViewModel item, int index)
    {
        if (item.ProcessActionViewModel == null)
            return;

        // 视频链接：https://www.youtube.com/watch?v=QxZ7v6OwMrE&list=PLrW43fNmjaQWwIdZxjZrx5FSXcNzaucOO&index=54  18:20
        var copy = new ProcessAvailableActionItemViewModel();
        copy.RestoreState(item.GetState());
        
        // Give the copy a new unique ID
        // 不使用 ViewModelBase 原来的 Id 值，而是获取一个新的 Id，
        // 用于解决在 Process 页面时，添加两个相同的 Available Actions 项 到 Actions List 后，点击 Save 按钮后报错的问题
        // 报错内容：System.InvalidOperationException: The instance of entity type 'ProcessActionEntity' cannot be tracked because another instance with the key value '{Id: 01a11b09-dfa1-7d87-85e1-55419f63eb31}' is already being tracked. When attaching existing entities, ensure that only one entity instance with a given key value is attached.
        copy.ProcessActionViewModel!.Id = Guid.CreateVersion7().ToString();
        
        if (index <= -1  || ProcessActionsList.Count == 0 || index > ProcessActionsList.Count)
            ProcessActionsList.Add(copy.ProcessActionViewModel!);
        else
            ProcessActionsList.Insert(index, copy.ProcessActionViewModel!);
        
        // Update sort order
        UpdateActionSortOrder();
    }

    // 视频链接：https://www.youtube.com/watch?v=zmsrQumi_Zo&list=PLrW43fNmjaQWwIdZxjZrx5FSXcNzaucOO&index=56    20:00
    [RelayCommand]
    private void UpdateActionSortOrder()
    {
        foreach (var (action, index) in ProcessActionsList.Select((x, idx) => (x, idx)))
        {
            // Sort order should match position in list
            action.SortOrder = index;
            
            // Update the Id（多余的，不需要，这里的 Id 不重要，因为有 SortOrder）
            // action.Id = $"{ProcessList.SelectedItemId}:{action.SortOrder}:{action.ActionId}";
        }
    }

    public async Task ReplaceProcessAvailableActionsList(ObservableCollection<ProcessActionViewModel> processActionsList)
    {
        if (ProcessActionsList.Any())
        {
            var confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Override actions",
                Message = "Are you sure you want to override the existing actions?",
                DialogWidth = 500,
            };
            
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);
            
            // Ignore if we clicked cancel
            if (!confirmViewModel.IsConfirmed)
                return;
        }

        ProcessActionsList = new ObservableCollection<ProcessActionViewModel>(processActionsList);
    }

    [RelayCommand]
    private async Task OpenFile()
    {
        if (SelectedSolidWorksFile is null)
        {
            var confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Open File",
                Message = $"Please select a SolidWorks File",
                GeometryIcon = GeometryIcon.Empty,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
        
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);
            return;
        }

        System.Diagnostics.Process.Start(new ProcessStartInfo()
        {
            FileName = SelectedSolidWorksFile.FilePath,
            UseShellExecute = true,
        });
    }

    [RelayCommand]
    private async Task OpenFolder()
    {
        if (SelectedSolidWorksFile is null)
        {
            var confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Open Folder",
                Message = $"Please select a SolidWorks File",
                GeometryIcon = GeometryIcon.Empty2,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
        
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);
            return;
        }

        var filePath = SelectedSolidWorksFile.FilePath;
        if (OperatingSystem.IsWindows())
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{filePath}\"");
        else if (OperatingSystem.IsMacOS())
            System.Diagnostics.Process.Start("open", $"-R \"{filePath}\"");
        else if (OperatingSystem.IsLinux())
            return;
    }

    [RelayCommand]
    private async Task FindDrawing()
    {
        if (SelectedSolidWorksFile is null)
        {
            var confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Open Drawing",
                Message = $"Please select a SolidWorks File",
                GeometryIcon = GeometryIcon.Empty2,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
        
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);
            return;
        }

        var drawingPath = Path.ChangeExtension(SelectedSolidWorksFile.FilePath, ".slddrw");
        if (!File.Exists(drawingPath))
        {
            var confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Open Drawing",
                Message = $"File does not exist{Environment.NewLine}{Environment.NewLine}{drawingPath}",
                GeometryIcon = GeometryIcon.Warning,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
        
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);

            return;
        }
        
        // Fix case
        drawingPath = Directory.GetFiles(Path.GetDirectoryName(drawingPath)!, Path.GetFileName(drawingPath)).First();
        
        // Don't add if already in the list
        if (SolidWorksFileList.Any(x => string.Equals(x.FilePath, drawingPath, StringComparison.OrdinalIgnoreCase)))
            return;
        
        SolidWorksFileList.Add(new SolidWorksFileDetails(drawingPath));
    }

    [RelayCommand]
    private async Task DeleteFileAsync()
    {
        ConfirmDialogViewModel confirmViewModel;
        
        if (SelectedSolidWorksFile is null)
        {
            confirmViewModel = new ConfirmDialogViewModel()
            {
                Title = "Delete File",
                Message = $"Please select a SolidWorks File",
                GeometryIcon = GeometryIcon.Empty2,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
        
            await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);
            return;
        }
        
        confirmViewModel = new ConfirmDialogViewModel()
        {
            Title = "Delete File",
            Message = $"Are you sure you want to remove file from the list?{Environment.NewLine}{Environment.NewLine}{SelectedSolidWorksFile.FileName}",
            DialogWidth = 500,
        };
        
        await _dialogService.ShowDialogAsync(_mainViewModel, confirmViewModel);

        if (!confirmViewModel.IsConfirmed)
            return;

        SolidWorksFileList.Remove(SelectedSolidWorksFile);
    }
    
    [RelayCommand]
    private async Task RunJobAsync()
    {
        // Validate: must have files and actions
        if (!SolidWorksFileList.Any() || !ProcessActionsList.Any())
        {
            var errorViewModel = new ConfirmDialogViewModel()
            {
                Title = "Open File",
                Message = "You need at least one file and one action to run a job.",
                GeometryIcon = GeometryIcon.Warning,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
            await _dialogService.ShowDialogAsync(_mainViewModel, errorViewModel);
            return;
        }

        // Build the job request
        var request = new BatchJobRequest
        {
            JobId = Guid.NewGuid().ToString("N"),
            JobName = ProcessActionsList.Count == 1
                ? ProcessActionsList[0].JobName
                : $"Batch — {ProcessActionsList.Count} actions",
            Description = string.Join(", ", ProcessActionsList.Select(a => a.JobName)),
            Files = SolidWorksFileList.Select(f => f.FilePath).ToList(),
            Actions = ProcessActionsList.Select(a => new JobActionInfo
            {
                ActionId = a.ActionId ?? a.Id,
                JobName = a.JobName,
                Description = a.Description,
                SortOrder = a.SortOrder,
            }).ToList(),
            QuickView = QuickView,
            SaveOnClose = SaveOnClose,
        };

        // Submit to host
        var response = await _batchProcessClient.SubmitJobAsync(request);

        if (!response.Accepted)
        {
            var errorViewModel = new ConfirmDialogViewModel()
            {
                Title = "Job Rejected",
                Message = response.Message,
                GeometryIcon = GeometryIcon.Error,
                DialogWidth = 500,
                ConfirmIsVisible = true,
                ApplyIsVisible = false,
                CancelIsVisible = false,
                ConfirmText = "OK",
            };
            await _dialogService.ShowDialogAsync(_mainViewModel, errorViewModel);
            return;
        }

        // Add job to the Jobs page and navigate there
        _mainViewModel.NavigateToJobsWithNewJob(request);
    }
    
}
