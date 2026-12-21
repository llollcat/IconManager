using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IconManager.App.Services;

/// <summary>
/// Именованный канал для передачи аргументов запуска от вторичных экземпляров первому.
/// В unpackaged-режиме AppInstance.RedirectActivationToAsync не доставляет аргументы командной строки,
/// поэтому пути папок передаются отдельно через канал (только для текущего пользователя).
/// </summary>
public sealed class ActivationPipeServer : IDisposable
{
    public static readonly string PipeName = BuildPipeName();

    private readonly CancellationTokenSource _cts = new();
    private readonly int _listenerCount;

    public event Action<IReadOnlyList<string>>? FoldersReceived;

    public ActivationPipeServer(int listenerCount = 3)
    {
        _listenerCount = Math.Max(1, listenerCount);
    }

    public void Start()
    {
        for (var i = 0; i < _listenerCount; i++)
        {
            _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
        }
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), bufferSize: 1024, leaveOpen: true) { AutoFlush = true };

                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                IReadOnlyList<string> folders = Array.Empty<string>();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    try
                    {
                        folders = JsonSerializer.Deserialize<List<string>>(line) ?? new List<string>();
                    }
                    catch
                    {
                        folders = Array.Empty<string>();
                    }
                }

                try
                {
                    await writer.WriteLineAsync("OK").ConfigureAwait(false);
                }
                catch
                {
                    // Вторичный экземпляр мог уже закрыть канал.
                }

                try
                {
                    FoldersReceived?.Invoke(folders);
                }
                catch
                {
                    // Обработчик не должен ломать цикл приёма.
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                try
                {
                    await Task.Delay(150, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    break;
                }
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _cts.Cancel();
        }
        catch
        {
            // Игнорируем.
        }
    }

    private static string BuildPipeName()
    {
        try
        {
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "|" + Environment.UserName;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(user.ToLowerInvariant()));
            return "IconManager.Pipe." + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        }
        catch
        {
            return "IconManager.Pipe.Default";
        }
    }
}

/// <summary>Клиент канала активации (используется вторичным экземпляром).</summary>
public static class ActivationPipeClient
{
    /// <summary>Отправляет пути папок первому экземпляру и ждёт подтверждения (не дольше timeout).</summary>
    public static async Task<bool> SendAsync(IReadOnlyList<string> folders, TimeSpan timeout)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                ActivationPipeServer.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            using var connectCts = new CancellationTokenSource(timeout);
            await client.ConnectAsync(connectCts.Token).ConfigureAwait(false);

            using var writer = new StreamWriter(client, new UTF8Encoding(false), bufferSize: 1024, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

            var payload = JsonSerializer.Serialize(folders);
            await writer.WriteLineAsync(payload).ConfigureAwait(false);

            var readTask = reader.ReadLineAsync();
            await Task.WhenAny(readTask, Task.Delay(TimeSpan.FromMilliseconds(900))).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
