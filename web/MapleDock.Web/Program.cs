using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using MapleDock.Web;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.ResponseCompression;

var builder = WebApplication.CreateBuilder(args);
// Cloud Run 이 들을 포트를 PORT 로 준다.
if (builder.Configuration["PORT"] is { } port) builder.WebHost.UseSetting(WebHostDefaults.HttpPortsKey, port);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddRazorComponents();
// 기본값은 한글을 한 글자에 8바이트(&#xAC00;)로 적는다. <, &, 따옴표는 이래도 바꿔 적는다.
builder.Services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));
// 시험 자료의 장비 조각이 200KB 에서 10KB 로 준다. 기본값인 가장 빠른 단계에서는 16KB 이고, 그리는 시간은 같다. 가장 빠른 단계의 br 은 25KB 로 더 커 gzip 만 쓴다.
// Cloud Run 이 TLS 를 풀고 http 로 넘기므로 EnableForHttps 는 필요 없다.
builder.Services.AddResponseCompression(options => options.Providers.Add<GzipCompressionProvider>());
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
// 브라우저는 gzip 으로만 압축해 보낸다. 나머지를 두면 깨진 br 이 InvalidOperationException 을 내 500 이 된다.
builder.Services.AddRequestDecompression(options =>
{
    options.DecompressionProviders.Remove("br");
    options.DecompressionProviders.Remove("deflate");
});
builder.AddLookup();

var app = builder.Build();
app.UseFrontGate();
app.UseSecurityHeaders();
app.UseFragmentGate();
app.UseResponseCompression();
app.UseRequestDecompression();
app.MapStaticAssets();
var assets = FingerprintedAssets.Of(app);
var modules = ModuleFolder.Of(assets);
app.UseModuleFolder(modules);
var pages = app.MapGroup("").WithMetadata(assets);
var lookup = app.Services.GetService<Lookup>();
pages.MapGet("/", () => new RazorComponentResult<Home>(new { ModuleFolder = modules, LookupId = lookup?.Seal.Id }));
pages.MapGet("/notices", () => new RazorComponentResult<Notices>());
pages.MapFragments();
if (lookup is not null) app.MapLookup(lookup);
app.Run();
