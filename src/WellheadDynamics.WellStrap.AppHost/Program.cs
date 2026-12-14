using System;
using Aspire.Hosting;
using WellheadDynamics.WellStrap.AppHost;

AppModel.KeepDashboardUsageHome();
var builder = DistributedApplication.CreateBuilder(args);
AppModel.Add(builder, AppModel.RepositoryRoot(AppContext.BaseDirectory));
builder.Build().Run();
