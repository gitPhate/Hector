using Hector.Data;
using Hector.Testing.Fixtures.Tests.WebApp;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using System;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Stands for the production registration, which no test may reach
builder.Services.AddSingleton<IAsyncDao>(_ => throw new InvalidOperationException("The production database is not available."));
builder.Services.AddSingleton<IGreeter, Greeter>();
builder.Services.AddSingleton<IShutdownListener, NoOpShutdownListener>();
builder.Services.AddHostedService<ShutdownNotifierService>();

WebApplication app = builder.Build();

app.MapGet("/connection-string", (IAsyncDao dao) => dao.ConnectionString);

app.Run();

public partial class Program;
