using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Web.Data;

public class WebOpenIddictSeedContributor : IDataSeedContributor, ITransientDependency
{
    private const string WebScopeName = "Web";
    private const string AppScopeName = "App";
    private const string SwaggerClientId = "Restaurant_Swagger";
    private const string ReactClientId = "Restaurant_React";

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
        await EnsureReactClientAsync();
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

    private async Task EnsureReactClientAsync()
    {
        var app = await _applicationManager.FindByClientIdAsync(ReactClientId);

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = ReactClientId,
            DisplayName = "Restaurant React SPA",
            // Public client — SPA'larda client secret güvenli saklanamaz
            ClientType = OpenIddictConstants.ClientTypes.Public,
            ConsentType = OpenIddictConstants.ConsentTypes.Implicit
        };

        // Endpoints
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Authorization);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Token);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Endpoint + "logout");

        // SPA için yalnızca Authorization Code + PKCE ve refresh token akışı gerekir.
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.RefreshToken);

        // Response types
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.Code);

        // Scopes
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.OpenId);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Profile);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Email);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Roles);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.OfflineAccess);
        descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + WebScopeName);

        // Redirect URIs
        descriptor.RedirectUris.Add(new Uri("http://localhost:5173/auth/callback"));
        descriptor.RedirectUris.Add(new Uri("https://localhost:5173/auth/callback"));

        // Post-logout Redirect URIs
        descriptor.PostLogoutRedirectUris.Add(new Uri("http://localhost:5173"));
        descriptor.PostLogoutRedirectUris.Add(new Uri("https://localhost:5173"));
        descriptor.PostLogoutRedirectUris.Add(new Uri("http://localhost:5173/auth/logout-callback"));
        descriptor.PostLogoutRedirectUris.Add(new Uri("https://localhost:5173/auth/logout-callback"));

        if (app == null)
        {
            await _applicationManager.CreateAsync(descriptor);
            return;
        }

        // İdempotent güncelleme: mevcut kaydı descriptor ile birebir senkronize et
        var existing = new OpenIddictApplicationDescriptor();
        await _applicationManager.PopulateAsync(existing, app);

        existing.DisplayName = descriptor.DisplayName;
        existing.ClientType = descriptor.ClientType;
        existing.ConsentType = descriptor.ConsentType;

        existing.Permissions.Clear();
        foreach (var permission in descriptor.Permissions)
        {
            existing.Permissions.Add(permission);
        }

        existing.Requirements.Clear();
        foreach (var requirement in descriptor.Requirements)
        {
            existing.Requirements.Add(requirement);
        }

        existing.RedirectUris.Clear();
        foreach (var uri in descriptor.RedirectUris)
        {
            existing.RedirectUris.Add(uri);
        }

        existing.PostLogoutRedirectUris.Clear();
        foreach (var uri in descriptor.PostLogoutRedirectUris)
        {
            existing.PostLogoutRedirectUris.Add(uri);
        }

        await _applicationManager.UpdateAsync(app, existing);
    }
}
