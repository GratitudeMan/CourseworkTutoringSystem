using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Infrastructure;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 15 * 1024 * 1024;
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOpts = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOpts.Issuer,
            ValidAudience = jwtOpts.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(
                    string.IsNullOrWhiteSpace(jwtOpts.SigningKey)
                        ? "REPLACE_WITH_YOUR_OWN_LONG_RANDOM_SECRET_AT_LEAST_32_CHARS"
                        : jwtOpts.SigningKey)),
            ClockSkew = TimeSpan.FromMinutes(2),
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "课业辅导系统 API",
        Version = "v1",
        Description = "MVP：作业拍照诊断、靶向训练、错题本、家长周报"
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header. Example: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer",
                },
            },
            Array.Empty<string>()
        },
    });
});
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "课业辅导系统 API v1");
        options.RoutePrefix = "swagger";
    });
    app.MapOpenApi();
}

app.UseCors();

var storageOptions = builder.Configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();
var localRoot = ResolveLocalStorageRoot(
    storageOptions.LocalRoot,
    app.Environment.ContentRootPath,
    app.Logger);
var uploadsPrefix = string.IsNullOrWhiteSpace(storageOptions.PublicUrlPrefix)
    ? "/uploads"
    : storageOptions.PublicUrlPrefix.TrimEnd('/');
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(localRoot),
    RequestPath = uploadsPrefix
});
// 静态文件未命中时直接 404，避免走到 FallbackPolicy 变成 401
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments(uploadsPrefix))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});

// 演示站：同端口托管 H5（内网穿透 8080 → 本域，前后端同源）
var demoWebRootCfg = builder.Configuration["Demo:WebRoot"];
IFileProvider? demoWebRootProvider = null;
if (!string.IsNullOrWhiteSpace(demoWebRootCfg))
{
    var demoWebRoot = Path.IsPathRooted(demoWebRootCfg)
        ? demoWebRootCfg
        : Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, demoWebRootCfg));
    if (Directory.Exists(demoWebRoot) && File.Exists(Path.Combine(demoWebRoot, "index.html")))
    {
        demoWebRootProvider = new PhysicalFileProvider(demoWebRoot);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = demoWebRootProvider });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = demoWebRootProvider });
        app.Logger.LogInformation("Demo H5 已启用 WebRoot={WebRoot}", demoWebRoot);
    }
    else
    {
        app.Logger.LogWarning("Demo:WebRoot 无效或缺少 index.html：{WebRoot}", demoWebRoot);
    }
}

// 内网穿透多为纯 HTTP，勿强制跳转 HTTPS
var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "";
if (urls.Contains("https://", StringComparison.OrdinalIgnoreCase))
    app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

if (demoWebRootProvider is not null)
{
    app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = demoWebRootProvider })
        .AllowAnonymous();
}

app.Run();

static string ResolveLocalStorageRoot(string? configured, string contentRoot, ILogger logger)
{
    var raw = string.IsNullOrWhiteSpace(configured) ? "data" : configured.Trim();
    var candidate = Path.IsPathRooted(raw)
        ? raw
        : Path.GetFullPath(Path.Combine(contentRoot, raw));
    try
    {
        var root = Path.GetPathRoot(candidate);
        if (!string.IsNullOrEmpty(root) && root.Contains(':') && !Directory.Exists(root))
            throw new DirectoryNotFoundException($"根路径不存在: {root}");
        Directory.CreateDirectory(candidate);
        return candidate;
    }
    catch (Exception ex)
    {
        var fallback = Path.GetFullPath(Path.Combine(contentRoot, "data"));
        Directory.CreateDirectory(fallback);
        logger.LogWarning(
            ex,
            "Storage.LocalRoot 不可用（{Configured}），已回退到 {Fallback}",
            candidate,
            fallback);
        return fallback;
    }
}
