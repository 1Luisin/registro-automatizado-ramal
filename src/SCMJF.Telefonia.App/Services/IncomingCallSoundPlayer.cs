using System.IO;
using System.Media;
using System.Windows.Media;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Infrastructure.Configuration;

namespace SCMJF.Telefonia.App.Services;

public interface IIncomingCallSoundPlayer
{
    IncomingCallSoundPlayback Play(Guid playbackId, string? customSoundPath);
    void StopPlayback(Guid playbackId);
}

public enum IncomingCallSoundPlayback
{
    Default,
    Custom,
    Fallback
}

public sealed class IncomingCallSoundPlayer(
    ILogger<IncomingCallSoundPlayer> logger) : IIncomingCallSoundPlayer, IDisposable
{
    private readonly Dictionary<Guid, MediaPlayer> _players = [];
    private bool _disposed;

    public IncomingCallSoundPlayback Play(Guid playbackId, string? customSoundPath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        StopPlayback(playbackId);

        if (string.IsNullOrWhiteSpace(customSoundPath))
        {
            SystemSounds.Asterisk.Play();
            return IncomingCallSoundPlayback.Default;
        }

        var path = customSoundPath.Trim();
        if (!File.Exists(path) || !TelefoniaSettings.IsSupportedPopupSound(path))
        {
            logger.LogWarning("O toque personalizado não está disponível; usando o som padrão");
            SystemSounds.Asterisk.Play();
            return IncomingCallSoundPlayback.Fallback;
        }

        try
        {
            var player = new MediaPlayer { Volume = 0.85 };
            player.MediaEnded += (_, _) => Release(playbackId, player);
            player.MediaFailed += (_, args) =>
            {
                logger.LogWarning(
                    "Falha ao reproduzir o toque personalizado: {ExceptionType}",
                    args.ErrorException?.GetType().Name ?? "MediaFailed");
                Release(playbackId, player);
                SystemSounds.Asterisk.Play();
            };
            _players[playbackId] = player;
            player.Open(new Uri(path, UriKind.Absolute));
            player.Play();
            return IncomingCallSoundPlayback.Custom;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or NotSupportedException)
        {
            logger.LogWarning(
                "Falha ao abrir o toque personalizado: {ExceptionType}",
                exception.GetType().Name);
            StopPlayback(playbackId);
            SystemSounds.Asterisk.Play();
            return IncomingCallSoundPlayback.Fallback;
        }
    }

    public void StopPlayback(Guid playbackId)
    {
        if (_players.Remove(playbackId, out var player))
        {
            player.Stop();
            player.Close();
        }
    }

    private void Release(Guid playbackId, MediaPlayer player)
    {
        if (_players.TryGetValue(playbackId, out var current) && ReferenceEquals(current, player))
        {
            _players.Remove(playbackId);
        }

        player.Close();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var playbackId in _players.Keys.ToArray())
        {
            StopPlayback(playbackId);
        }
    }
}
