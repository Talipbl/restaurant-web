using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Web.Data;

public class WebOpenIddictSeedContributor : IDataSeedContributor, ITransientDependency
{
    private const string WebScopeName = "Web";
    private const string AppScopeName = "App";
    private const string SwaggerClientId = "Restaurant_Swagger";

    private readonly IOpenIddictScopeManager _scopeManager;
    private readonly IOpenIddictApplicationManager _applicationManager;

    public WebOpenIddictSeedContributor(
        IOpenIddictScopeManager scopeManager,
        IOpenIddictApplicationManager applicationManager)
    {
        _scopeManager = scopeManager;
        _applicationManager = applicationManager;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        await EnsureWebScopeAsync();
        await EnsureSwaggerClientAsync();
    }

    private async Task EnsureWebScopeAsync()
    {
        if (await _scopeManager.FindByNameAsync(WebScopeName) != null)
        {
            return;
        }

        var scope = new OpenIddictScopeDescriptor
        {
            Name = WebScopeName,
            DisplayName = "Web API"
        };

        // Resource name = audience we will validate against ("Web")
        scope.Resources.Add(WebScopeName);

        await _scopeManager.CreateAsync(scope);
    }

    private async Task EnsureSwaggerClientAsync()
    {
        var app = await _applicationManager.FindByClientIdAsync(SwaggerClientId);

        // Build the full desired descriptor (used both for create & update)
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = SwaggerClientId,
            DisplayName = "Restaurant Swagger"
        };

        // Token endpoint
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Token);

        // Grants
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.Password);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.RefreshToken);

        // Standard OIDC scopes
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.OpenId);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Profile);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Email);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Roles);

        // Custom API scope: "Web"
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + WebScopeName);

        if (app == null)
        {
            await _applicationManager.CreateAsync(descriptor);
            return;
        }

        // Update existing app to ensure permissions are present (idempotent)
        var existing = new OpenIddictApplicationDescriptor();
        await _applicationManager.PopulateAsync(existing, app);

        // Merge permissions (keep existing + add missing)
        existing.DisplayName ??= descriptor.DisplayName;

        foreach (var permission in descriptor.Permissions)
        {
            if (!existing.Permissions.Contains(permission, StringComparer.Ordinal))
            {
                existing.Permissions.Add(permission);
            }
        }

        await _applicationManager.UpdateAsync(app, existing);
    }
}
