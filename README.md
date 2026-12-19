# WellStrap

Well and production gauging management

## About this solution

This is a layered startup solution based on [Domain Driven Design (DDD)](https://abp.io/docs/latest/framework/architecture/domain-driven-design) practises. All the fundamental ABP modules are already installed. Check the [Application Startup Template](https://abp.io/docs/latest/solution-templates/layered-web-application) documentation for more info.

### Pre-requirements

* [.NET11.0+ SDK](https://dotnet.microsoft.com/download/dotnet)
* [Node v18 or 20](https://nodejs.org/en)

### Configurations

The solution comes with a default configuration that works out of the box. However, you may consider to change the following configuration before running your solution:


### Before running the application

* Run `abp install-libs` command on your solution folder to install client-side package dependencies. This step is automatically done when you create a new solution, if you didn't especially disabled it. However, you should run it yourself if you have first cloned this solution from your source control, or added a new client-side package dependency to your solution.
* Run `WellheadDynamics.WellStrap.DbMigrator` to create the initial database. This step is also automatically done when you create a new solution, if you didn't especially disabled it. This should be done in the first run. It is also needed if a new database migration is added to the solution later.
* For development, `dotnet run --project src/WellheadDynamics.WellStrap.AppHost` starts the API host and the React watcher together under an Aspire dashboard. It is optional; see "Starting with Aspire" in `docs/operations/first-run.md`.

#### Running in production

Outside development the site and the upgrade command must be given their secrets from outside, and refuse to start on the ones in this repository. The settings, and how to make the certificate that signs sign-in tokens, are in [docs/operations/production-settings.md](docs/operations/production-settings.md). Putting the site on a shared Windows host, step by step, is in [docs/operations/deploying-to-shared-hosting.md](docs/operations/deploying-to-shared-hosting.md). Backing up, restoring, and checking a restore are in [docs/operations/backup-and-restore.md](docs/operations/backup-and-restore.md).

### Solution structure

This is a layered monolith application that consists of the following applications:

* `WellheadDynamics.WellStrap.DbMigrator`: A console application which applies the migrations and also seeds the initial data. It is useful on development as well as on production environment.
* `WellheadDynamics.WellStrap.HttpApi.Host`: ASP.NET Core API application that is used to expose the APIs to the clients.

#### Test Projects

The `test` folder contains the following test projects:

* `WellheadDynamics.WellStrap.Application.Tests`: Application layer tests.
* `WellheadDynamics.WellStrap.Domain.Tests`: Domain layer tests.
* `WellheadDynamics.WellStrap.EntityFrameworkCore.Tests`: Entity Framework Core integration tests.



## Deploying the application

Deploying an ABP application follows the same process as deploying any .NET or ASP.NET Core application. However, there are important considerations to keep in mind. For detailed guidance, refer to ABP's [deployment documentation](https://abp.io/docs/latest/Deployment/Index).

### Additional resources

You can see the following resources to learn more about your solution and the ABP Framework:

* [Web Application Development Tutorial](https://abp.io/docs/latest/tutorials/book-store/part-1)
* [Application Startup Template](https://abp.io/docs/latest/startup-templates/application/index)
