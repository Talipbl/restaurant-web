# Restaurant.Web

## About this solution

This is a minimalist, non-layered startup solution with the ABP Framework. All the fundamental ABP modules are already installed.

## Database Migration and Seeding

The application uses **`WebMigrationsDbContext`** as the single source of truth for EF Core migrations. This context is free of runtime-only service dependencies (e.g. OU query filters) and is therefore safe to use at design-time and during the `--migrate-database` startup run.

### First-time / update setup

```bash
# 1. Migrate the database schema AND seed initial data (including OpenIddict clients)
dotnet run --project Restaurant.Web -- --migrate-database

# 2. Start the application
dotnet run --project Restaurant.Web
```

Running `--migrate-database` will:
1. Apply all pending EF Core migrations via `WebMigrationsDbContext`.
2. Run all `IDataSeedContributor` implementations, including `OpenIddictDataSeedContributor`, which creates the `Restaurant_Swagger` OpenIddict client.

### Adding a new migration

```bash
dotnet ef migrations add <MigrationName> \
  --project Restaurant.Web \
  --context WebMigrationsDbContext
```

## API Authentication (JWT Bearer)

The application uses OpenIddict for token issuance. Obtain a JWT access token via the password grant and then pass it as a Bearer header on every API request.

> **Prerequisite:** run `--migrate-database` at least once so that the `Restaurant_Swagger` OpenIddict client is seeded into the database.

### 1. Obtain a token

```bash
curl -k -X POST https://localhost:44361/connect/token \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "grant_type=password" \
  -d "client_id=Restaurant_Swagger" \
  -d "username=admin" \
  -d "password=1q2w3E*" \
  -d "scope=openid profile email roles"
```

Example response:

```json
{
  "access_token": "<JWT>",
  "token_type": "Bearer",
  "expires_in": 3600
}
```

### 2. Call a protected endpoint

```bash
curl -X GET https://localhost:44361/api/app/... \
  -H "Authorization: Bearer <JWT>"
```

### 3. Swagger UI

Open `/swagger` in the browser, click **Authorize**, paste the `access_token` value, and all subsequent requests will include the Bearer header automatically.

### Pre-requirements

* [.NET10.0+ SDK](https://dotnet.microsoft.com/download/dotnet)
* [Node v18 or 20](https://nodejs.org/en)

## Before running the application

### Generating a Signing Certificate

In the production environment, you need to use a production signing certificate. ABP Framework sets up signing and encryption certificates in your application and expects an `openiddict.pfx` file in your application.

This certificate is already generated when you created the solution, so most of the time you don't need to generate it yourself. However, if you need to generate a certificate, you can use the following command:

```bash
dotnet dev-certs https -v -ep openiddict.pfx -p c4d814b3-6ad4-45e9-8c3f-a9db73b23b52
```

> `c4d814b3-6ad4-45e9-8c3f-a9db73b23b52` is the password of the certificate, you can change it to any password you want.

It is recommended to use **two** RSA certificates, distinct from the certificate(s) used for HTTPS: one for encryption, one for signing.

For more information, please refer to: [OpenIddict Certificate Configuration](https://documentation.openiddict.com/configuration/encryption-and-signing-credentials.html#registering-a-certificate-recommended-for-production-ready-scenarios)

> Also, see the [Configuring OpenIddict](https://abp.io/docs/latest/Deployment/Configuring-OpenIddict#production-environment) documentation for more information.

### Install Client-Side libraries

Run the following command in your solution directory. This step is automatically done when you create a new solution, if you didn't especially disabled it. However, you should run it yourself if you have first cloned this solution from your source control, or added a new client-side package dependency to your solution.

```bash
abp install-libs
```

> This command installs all NPM packages for MVC/Razor Pages and Blazor Server UIs and this command is already run by the ABP CLI, so most of the time you don't need to run this command manually.

## Deploying the application

Deploying an ABP application follows the same process as deploying any .NET or ASP.NET Core application. However, there are important considerations to keep in mind. For detailed guidance, refer to ABP's [deployment documentation](https://abp.io/docs/latest/Deployment/Index).

### How to deploy on Docker

The application provides the related `Dockerfiles` and `docker-compose` file with scripts. You can build the docker images and run them using docker-compose. The necessary database, DbMigrator, and the application will be running on docker with health checks in an isolated docker network.

#### Creating the Docker images

Navigate to [etc/build](./etc/build) folder and run the `build-images-locally.ps1` script. You can examine the script to set **image tag** for your images. It is `latest` by default.

#### Running the Docker images using Docker-Compose

Navigate to [etc/docker](./etc/docker) folder and run the `run-docker.ps1` script. The script will generate developer certificates (if it doesn't exist already) with `dotnet dev-certs` command to use HTTPS. Then, the script runs the provided docker-compose file on detached mode.

> Not: Developer certificate is only valid for **localhost** domain. If you want to deploy to a real DNS in a production environment, use LetsEncrypt or similar tools.

#### Stopping the Docker containers

Navigate to [etc/docker](./etc/docker) folder and run the `stop-docker.ps1` script. The script stops and removes the running containers.

### Additional resources

You can see the following resources to learn more about your solution and the ABP Framework:

* [Application (Single Layer) Startup Template](https://abp.io/docs/latest/startup-templates/application-single-layer/index)
