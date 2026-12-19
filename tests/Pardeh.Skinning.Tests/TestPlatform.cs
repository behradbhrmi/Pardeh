using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Headless;

namespace Pardeh.Skinning.Tests;

/// <summary>
/// The headless Skia platform that every test which draws needs. There is one lock for the whole run: test classes run in
/// parallel, and a second setup attempt fails at once even while the first is still under way, so a class with a lock of its
/// own could start drawing before the platform was ready.
/// </summary>
/// <remarks>
/// Avalonia is started on a thread of its own, because a window works only on the thread that started it. Tests that touch
/// controls run there. The work queue also acts as the synchronization-context queue for asynchronous UI tests.
/// </remarks>
internal static class TestPlatform
{
    private static readonly object Gate = new();
    private static readonly BlockingCollection<Action> Work = [];
    private static bool _up;

    private sealed class UiSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) =>
            Work.Add(() => callback(state));

        public override void Send(SendOrPostCallback callback, object? state)
        {
            Exception? failure = null;
            using var done = new ManualResetEventSlim();
            Work.Add(() =>
            {
                try
                {
                    callback(state);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    done.Set();
                }
            });
            done.Wait();
            if (failure is not null)
                ExceptionDispatchInfo.Throw(failure);
        }
    }

    public static void Ensure()
    {
        lock (Gate)
        {
            if (_up)
                return;
            using var ready = new ManualResetEventSlim();
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }

                ready.Set();
                foreach (var work in Work.GetConsumingEnumerable())
                    work();
            })
            { IsBackground = true, Name = "Avalonia tests" };
            thread.Start();
            ready.Wait();
            if (failure is not null)
                ExceptionDispatchInfo.Throw(failure);
            _up = true;
        }
    }

    /// <summary>Runs a synchronous test body on the thread Avalonia was started on.</summary>
    public static void OnUiThread(Action body)
    {
        Ensure();
        using var done = new ManualResetEventSlim();
        Exception? failure = null;
        Work.Add(() =>
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
    }

    /// <summary>
    /// Runs an asynchronous test body on the Avalonia thread. Its awaits capture a synchronization context whose
    /// continuations are drained by the UI thread, so controls are never resumed on a pool thread after an incomplete await.
    /// </summary>
    public static Task OnUiThreadAsync(Func<Task> body)
    {
        Ensure();
        using var done = new ManualResetEventSlim();
        Exception? failure = null;
        Work.Add(() =>
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new UiSynchronizationContext());
            try
            {
                var operation = body();
                operation.GetAwaiter().OnCompleted(() => Work.Add(() =>
                {
                    try
                    {
                        operation.GetAwaiter().GetResult();
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        done.Set();
                    }
                }));
            }
            catch (Exception ex)
            {
                failure = ex;
                SynchronizationContext.SetSynchronizationContext(previous);
                done.Set();
            }
        });
        done.Wait();
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
        return Task.CompletedTask;
    }
}
