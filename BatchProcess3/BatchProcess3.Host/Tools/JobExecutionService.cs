using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BatchProcess3.Core.Jobs;

namespace BatchProcess3.Host.Tools;

public class JobExecutionService
{
    private readonly ConcurrentDictionary<string, JobExecutionState> _jobs = new();
    private readonly Random _random = new();

    public event Action? JobsChanged;

    public IReadOnlyCollection<JobExecutionState> GetAllJobs() => _jobs.Values.ToList();

    public JobExecutionState? GetJobState(string jobId) => _jobs.GetValueOrDefault(jobId);

    public BatchJobResponse SubmitJob(BatchJobRequest request)
    {
        var state = new JobExecutionState
        {
            JobId = request.JobId,
            JobName = request.JobName,
            Description = request.Description,
            TotalFiles = request.Files.Count,
        };

        _jobs[request.JobId] = state;
        JobsChanged?.Invoke();

        _ = Task.Run(() => ProcessJobAsync(request, state));

        return new BatchJobResponse
        {
            JobId = request.JobId,
            Accepted = true,
            Message = $"Job '{request.JobName}' accepted with {request.Files.Count} files and {request.Actions.Count} actions"
        };
    }

    public BatchJobProgressResponse? GetProgress(string jobId)
    {
        if (!_jobs.TryGetValue(jobId, out var state))
            return null;

        return new BatchJobProgressResponse
        {
            JobId = state.JobId,
            Status = state.Status,
            TotalFiles = state.TotalFiles,
            CompletedFiles = state.CompletedFiles,
            CurrentFileName = state.CurrentFileName,
            CurrentActionName = state.CurrentActionName,
            Errors = [.. state.Errors],
            Steps = [.. state.Steps],
            /*
             以上是 **C# 12 引入的集合表达式（Collection Expressions）**，配合**扩展集合语法 `..`（spread 展开运算符）**。
             等价语义：把 `state.Errors` 里面所有元素拿出来，放到一个**新集合**里，赋值给 `Errors`。
             ⚠️ 重点：**这是浅拷贝，不是引用同一个集合对象！**
                 - `Errors` 和 `state.Errors` 是两个独立集合；
                 - 修改 `Errors.Add()` 不会影响 `state.Errors`；
                 - 集合里面存的元素（引用类型）本身还是同一个引用，只是容器不同。*/
            IsComplete = state.IsComplete,
            ElapsedMs = state.Stopwatch.ElapsedMilliseconds,
        };
    }

    private async Task ProcessJobAsync(BatchJobRequest request, JobExecutionState state)
    {
        var hasErrors = false;

        /*
            在这段代码中，使用 `try-catch-finally` 结构的主要原因是为了确保在处理批量作业时能够有效地捕获和处理可能发生的异常，同时保证资源的正确释放和状态的更新。具体原因如下：
            1. **异常捕获**：在处理文件和执行操作的过程中，可能会发生各种异常，例如文件无法打开、操作失败、磁盘写入错误等。通过使用 `try-catch`，可以捕获这些异常并记录错误信息，而不会导致整个批量作业中断。
            2. **状态更新**：无论作业是否成功完成，都需要更新作业的状态信息（如 `state.Status`、`state.IsComplete` 等）。使用 `finally` 块可以确保在作业处理结束后，无论是否发生异常，都会执行状态更新和资源释放的操作。
         */
        try
        {
            foreach (var filePath in request.Files)
            {
                var fileName = Path.GetFileName(filePath);
                state.CurrentFileName = fileName;

                // Simulate opening the file
                state.CurrentActionName = "Opening file...";
                JobsChanged?.Invoke();
                var stepWatch = Stopwatch.StartNew();
                await Task.Delay(_random.Next(300, 800));

                state.Steps.Add(new JobStepDetail
                {
                    FileName = fileName,
                    ActionName = "Open File",
                    Status = "Success",
                    DurationMs = stepWatch.ElapsedMilliseconds,
                });

                foreach (var action in request.Actions.OrderBy(a => a.SortOrder))
                {
                    state.CurrentActionName = action.JobName;
                    JobsChanged?.Invoke();

                    stepWatch = Stopwatch.StartNew();
                    await Task.Delay(_random.Next(500, 2000));

                    // ~10% chance of failure
                    if (_random.Next(100) < 10)
                    {
                        var errorMessage = GenerateRandomError(fileName, action.JobName);
                        state.Errors.Add(errorMessage);
                        hasErrors = true;

                        state.Steps.Add(new JobStepDetail
                        {
                            FileName = fileName,
                            ActionName = action.JobName,
                            Status = "Failed",
                            DurationMs = stepWatch.ElapsedMilliseconds,
                            ErrorMessage = errorMessage,
                        });

                        continue;
                    }

                    // Simulate saving if applicable
                    if (action.JobName.Contains("Save", StringComparison.OrdinalIgnoreCase) ||
                        action.JobName.Contains("Export", StringComparison.OrdinalIgnoreCase))
                    {
                        state.CurrentActionName = $"Saving {fileName}...";
                        JobsChanged?.Invoke();
                        await Task.Delay(_random.Next(200, 600));

                        // ~5% chance of failure
                        if (_random.Next(100) < 5)
                        {
                            var saveError = $"Failed to save '{fileName}': Disk write error (simulated)";
                            state.Errors.Add(saveError);
                            hasErrors = true;

                            state.Steps.Add(new JobStepDetail
                            {
                                FileName = fileName,
                                ActionName = action.JobName,
                                Status = "Failed",
                                DurationMs = stepWatch.ElapsedMilliseconds,
                                ErrorMessage = saveError,
                            });

                            continue;
                        }
                    }

                    // Success
                    state.Steps.Add(new JobStepDetail
                    {
                        FileName = fileName,
                        ActionName = action.JobName,
                        Status = "Success",
                        DurationMs = stepWatch.ElapsedMilliseconds,
                    });
                }

                // Simulate closing the file
                state.CurrentActionName = "Closing file...";
                JobsChanged?.Invoke();
                stepWatch = Stopwatch.StartNew();
                await Task.Delay(_random.Next(100, 300));

                state.Steps.Add(new JobStepDetail
                {
                    FileName = fileName,
                    ActionName = "Close File",
                    Status = "Success",
                    DurationMs = stepWatch.ElapsedMilliseconds,
                });

                state.CompletedFiles++;
                JobsChanged?.Invoke();
            }

            state.Status = hasErrors ? "Failed" : "Success";
        }
        catch (Exception ex)
        {
            state.Status = "Failed";
            state.Errors.Add($"Unexpected error: {ex.Message}");
        }
        finally
        {
            state.Stopwatch.Stop();
            state.IsComplete = true;
            state.CurrentFileName = "";
            state.CurrentActionName = "";
            JobsChanged?.Invoke();
        }
    }

    private string GenerateRandomError(string fileName, string actionName)
    {
        var errors = new[]
        {
            $"'{fileName}': Access denied while running '{actionName}'",
            $"'{fileName}': File locked by another process during '{actionName}'",
            $"'{fileName}': Timeout waiting for response in '{actionName}'",
            $"'{fileName}': Invalid data format encountered in '{actionName}'",
            $"'{fileName}': Out of memory while processing '{actionName}'",
        };

        return errors[_random.Next(errors.Length)];
    }
}

public class JobExecutionState
{
    public string JobId { get; set; } = "";
    public string JobName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "Running";
    public int TotalFiles { get; set; }
    public int CompletedFiles { get; set; }
    public string CurrentFileName { get; set; } = "";
    public string CurrentActionName { get; set; } = "";
    public List<string> Errors { get; set; } = [];
    public List<JobStepDetail> Steps { get; set; } = [];
    public bool IsComplete { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.Now;
    public Stopwatch Stopwatch { get; set; } = Stopwatch.StartNew();
}