using System.Text.Json.Nodes;
using ScooterShare.Telemetry.Mqtt;

namespace ScooterShare.Telemetry.Provisioning;

/// <summary>Thrown when the broker rejects a Dynamic Security command; the caller's retry policy takes over.</summary>
internal sealed class BrokerCommandException(string command, string error)
    : Exception($"Dynamic Security command '{command}' failed: {error}")
{
    public string Command { get; } = command;

    public string Error { get; } = error;
}

/// <summary>
/// Brings the broker's roles and clients to the wanted state. Every method is "create, or overwrite if it already
/// exists", so calling it twice (a redelivered event, a restart) gives the same result as calling it once.
/// </summary>
/// <remarks>
/// The plugin's <c>modifyRole</c>/<c>modifyClient</c> replace the whole ACL list, password and role list, which is why no
/// diffing is needed. <c>addClientRole</c> is avoided on purpose: Mosquitto 2.1 answers "Internal error" when the
/// client already has the role.
/// </remarks>
internal sealed class BrokerAccessManager(DynamicSecurityClient dynamicSecurity)
{
    private const string RoleAlreadyExists = "Role already exists";
    private const string ClientAlreadyExists = "Client already exists";

    public async Task EnsureRoleAsync(BrokerRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);

        var created = await dynamicSecurity.ExecuteAsync(RoleCommand("createRole", role), cancellationToken);
        if (created.Error == RoleAlreadyExists)
        {
            ThrowIfFailed(await dynamicSecurity.ExecuteAsync(RoleCommand("modifyRole", role), cancellationToken));
            return;
        }

        ThrowIfFailed(created);
    }

    /// <summary>Creates the client with exactly these roles and this password, or resets an existing one to them.</summary>
    public async Task EnsureClientAsync(string username, string password, string textName, IReadOnlyList<string> roles, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(roles);

        var created = await dynamicSecurity.ExecuteAsync(ClientCommand("createClient", username, password, textName, roles), cancellationToken);
        if (created.Error == ClientAlreadyExists)
        {
            ThrowIfFailed(await dynamicSecurity.ExecuteAsync(ClientCommand("modifyClient", username, password, textName, roles), cancellationToken));
            return;
        }

        ThrowIfFailed(created);
    }

    private static JsonObject RoleCommand(string command, BrokerRole role) => new()
    {
        ["command"] = command,
        ["rolename"] = role.Name,
        ["textdescription"] = role.Description,
        ["allowwildcardsubs"] = role.AllowWildcardSubscriptions,
        ["acls"] = new JsonArray([.. role.Acls.Select(acl => (JsonNode)new JsonObject
        {
            ["acltype"] = acl.AclType,
            ["topic"] = acl.Topic,
            ["priority"] = acl.Priority,
            ["allow"] = acl.Allow,
        })]),
    };

    private static JsonObject ClientCommand(string command, string username, string password, string textName, IReadOnlyList<string> roles) => new()
    {
        ["command"] = command,
        ["username"] = username,
        ["password"] = password,
        ["textname"] = textName,
        ["roles"] = new JsonArray([.. roles.Select(r => (JsonNode)new JsonObject { ["rolename"] = r })]),
    };

    private static void ThrowIfFailed(DynamicSecurityResponse response)
    {
        if (!response.IsSuccess)
        {
            TelemetryService.BrokerCommandFailures.Add(1);
            throw new BrokerCommandException(response.Command, response.Error!);
        }
    }
}
