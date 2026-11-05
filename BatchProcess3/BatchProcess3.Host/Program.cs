using Avalonia;
using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BatchProcess3.Core;
using BatchProcess3.Core.Jobs;
using BatchProcess3.Core.SolidWorksHost;
using BatchProcess3.Host.SolidWorks;
using BatchProcess3.Host.Tools;
using BatchProcess3.Host.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BatchProcess3.Host;

sealed class Program
{
    private static CancellationTokenSource _cts = new CancellationTokenSource();

    public static WebApplication? WebApp { get; private set; }
    
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Inject services
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<BatchProcessHost>();
        builder.Services.AddSingleton<JobExecutionService>();
        
        builder.WebHost.UseUrls($"http://0.0.0.0:{BatchProcessHostUrls.DefaultPort}");

        WebApp = builder.Build();
        
        // Existing endpoints
        WebApp.MapGet("/", ([FromServices] BatchProcessHost host) 
            => $"BatchProcess Host — {host.GetSolidWorksVersion()}");

        WebApp.MapGet(BatchProcessHostUrls.Ping, () 
            => new { Name = "BatchProcess Host", Version = "3.0.0" });
        
        WebApp.MapGet(BatchProcessHostUrls.SolidWorksActiveFileList, ([FromServices] BatchProcessHost host)
            => host.GetActiveFileReferences());

        // Job submission endpoint
        WebApp.MapPost(BatchProcessHostUrls.JobsSubmit, ([FromBody] BatchJobRequest request, [FromServices] JobExecutionService jobService) 
            => jobService.SubmitJob(request));

        // Job progress endpoint
        WebApp.MapGet("/jobs/{id}/progress", (string id, [FromServices] JobExecutionService jobService) =>
        {
            var progress = jobService.GetProgress(id);
            return progress is not null ? Microsoft.AspNetCore.Http.Results.Ok(progress) : Microsoft.AspNetCore.Http.Results.NotFound();
        });
        
        // Start a UDP discovery listener - respond to broadcast discovery requests from clients
        Task.Run(async () =>
        {
            using var udp = new UdpClient(BatchProcessHostUrls.DiscoveryPort);

            try
            {
                // Infinite loop until cancelled
                while (!_cts.IsCancellationRequested)
                {
                    var result = await udp.ReceiveAsync(_cts.Token);
                    var message = Encoding.UTF8.GetString(result.Buffer);
                    if (message == BatchProcessHostUrls.DiscoveryRequest)
                    {
                        var response = Encoding.UTF8.GetBytes(BatchProcessHostUrls.DiscoveryResponse);
                        await udp.SendAsync(response, result.RemoteEndPoint, _cts.Token);
                    }
                }
            }
            catch (Exception e)
            {
                // ignored
            }
            
        });
        // 以上一个**长时间运行的循环**，线程池线程本意是短任务，长时间占住会影响线程池调度；长时间后台监听更推荐 `LongRunning` 选项
        // var discoveryTask = Task.Factory.StartNew(async () =>
        // {
        //     using var udp = new UdpClient(BatchProcessHostUrls.DiscoveryPort);
        //
        //     try
        //     {
        //         // Infinite loop until cancelled
        //         while (!_cts.IsCancellationRequested)
        //         {
        //             var result = await udp.ReceiveAsync(_cts.Token);
        //             var message = Encoding.UTF8.GetString(result.Buffer);
        //             if (message == BatchProcessHostUrls.DiscoveryRequest)
        //             {
        //                 var response = Encoding.UTF8.GetBytes(BatchProcessHostUrls.DiscoveryResponse);
        //                 await udp.SendAsync(response, result.RemoteEndPoint, _cts.Token);
        //             }
        //         }
        //     }
        //     catch (Exception e)
        //     {
        //         // ignored
        //     }
        // }, _cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

        // Start kestrel on background thread
        Task.Run(() => WebApp.RunAsync(_cts.Token));

        try
        {
            // Run Avalonia
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            // Close kestrel
            _cts.Cancel();
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
// #if DEBUG
//             .WithDeveloperTools()
// #endif
            .WithInterFont()
            .LogToTrace();
}