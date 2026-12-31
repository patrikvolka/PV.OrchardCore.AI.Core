using OrchardCore.Security.Permissions;

namespace PV.OrchardCore.AI.Core;

public sealed class Permissions : IPermissionProvider
{
    /// <summary>
    /// Správa připojení a katalogu modelů. Zahrnuje zadání URL, na které se server připojuje,
    /// proto ji mají mít jen správci (riziko SSRF).
    /// </summary>
    public static readonly Permission ManageAIConnections = new("ManageAIConnections", "Manage AI connections and models");

    private static readonly IEnumerable<Permission> _allPermissions = [ManageAIConnections];

    public Task<IEnumerable<Permission>> GetPermissionsAsync() => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = "Administrator",
            Permissions = _allPermissions,
        },
    ];
}
