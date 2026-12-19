using LotusSound.Core.QuickSwitch;

namespace LotusSound.Infrastructure.Audio;

/// <summary>Screen tests with fake audio: the default device is never changed (switches report "não verificado").</summary>
public sealed class NoDefaultOutputSetter : IDefaultOutputSetter
{
    public bool IsAvailable => false;
    public Task<bool> SetDefaultAsync(string endpointId, CancellationToken cancellation) => Task.FromResult(false);
}
