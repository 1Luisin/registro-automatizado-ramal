using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface IDeviceRepository
{
    Task<Device?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Device?> GetByMacAddressAsync(string normalizedMacAddress, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Device>> ListEnabledAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Device device, CancellationToken cancellationToken = default);
    Task UpdateAsync(Device device, CancellationToken cancellationToken = default);
    Task UpdateTelemetryAsync(DeviceTelemetryUpdate update, CancellationToken cancellationToken = default);
}
