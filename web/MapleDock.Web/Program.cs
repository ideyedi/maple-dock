using MapleDock.Web;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);
// Cloud Run 이 들을 포트를 PORT 로 준다.
if (builder.Configuration["PORT"] is { } port) builder.WebHost.UseSetting(WebHostDefaults.HttpPortsKey, port);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddRazorComponents();

var app = builder.Build();
app.UseSecurityHeaders();
app.MapStaticAssets();
app.MapGet("/", () => new RazorComponentResult<Home>());
app.MapFragments();
app.Run();
