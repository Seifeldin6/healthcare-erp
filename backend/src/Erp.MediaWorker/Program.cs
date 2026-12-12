using Erp.MediaWorker;
using Erp.Modules.Core;
using Erp.Modules.Core.Media.Storage;
using Erp.SharedKernel.Configuration;

// The media worker runs as its own process and container (docker-compose service "media-worker"): heavy media work
// never runs inside the API. It shares the database (core.stored_files is its queue) and the object storage.
var builder = Host.CreateApplicationBuilder(args);

// Own file names, so the worker's settings never collide with the API's appsettings.json in shared output folders;
// environment variables and arguments are added again so they still win.
builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "mediaworker.json"), optional: true)
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, $"mediaworker.{builder.Environment.EnvironmentName}.json"), optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

DatabaseConnection.ApplyPassword(builder.Configuration);
MediaWorkerRegistration.Validate(builder.Configuration, builder.Environment.IsDevelopment());

builder.Services.AddCoreDbContext(builder.Configuration);
builder.Services.AddMediaStorage(builder.Configuration);
builder.Services.AddMediaProcessing(builder.Configuration);
builder.Services.AddHostedService<MediaWorkerService>();

builder.Build().Run();
