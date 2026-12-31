using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Připojení se ukládají do nastavení webu (sekce <see cref="AISettings"/>), tajemství šifrovaně.
/// Data Protection v OrchardCore je oddělená pro každý tenant.
/// </summary>
public sealed class AIConnectionStore(
    ISiteService siteService,
    IDataProtectionProvider dataProtectionProvider,
    ILogger<AIConnectionStore> logger) : IAIConnectionStore
{
    private const string ProtectorPurpose = "PV.OrchardCore.AI.Core.ConnectionSecret";

    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);

    public async Task<IReadOnlyList<AIConnection>> GetConnectionsAsync()
    {
        var site = await siteService.GetSiteSettingsAsync();

        return site.GetOrCreate<AISettings>().Connections;
    }

    public async Task<AIConnection?> LoadConnectionForUpdateAsync(string name)
    {
        var site = await siteService.LoadSiteSettingsAsync();

        return site.GetOrCreate<AISettings>().Connections.FirstOrDefault(c => c.Name == name);
    }

    public async Task SaveConnectionAsync(AIConnection connection)
    {
        var site = await siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<AISettings>();

        settings.Connections.RemoveAll(c => c.Name == connection.Name);
        settings.Connections.Add(connection);
        settings.Connections.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));

        site.Put(settings);
        await siteService.UpdateSiteSettingsAsync(site);
    }

    public async Task<bool> DeleteConnectionAsync(string name)
    {
        var site = await siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<AISettings>();

        if (settings.Connections.RemoveAll(c => c.Name == name) == 0)
        {
            return false;
        }

        site.Put(settings);
        await siteService.UpdateSiteSettingsAsync(site);

        return true;
    }

    public string ProtectSecret(string secret) => _protector.Protect(secret);

    public string? UnprotectSecret(AIConnection connection)
    {
        if (string.IsNullOrEmpty(connection.ProtectedSecret))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(connection.ProtectedSecret);
        }
        catch (CryptographicException ex)
        {
            // Typicky po obnově databáze na jiném serveru bez klíčů Data Protection – klíč je nutné zadat znovu.
            logger.LogWarning(ex, "The secret of the AI connection {Connection} cannot be decrypted. Enter it again in the admin.", connection.Name);
            return null;
        }
    }
}
