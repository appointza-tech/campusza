using Campusza.Middlewares;
using Campusza.Utils;
using System.IO.Compression;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;

namespace Campusza
{
    public partial class Program
    {
        public static async Task Main(string[] args)
        {
            var app = CreateWebApplication(args);
            try
            {
                var preset = new Preset();
                await preset.Start(app);
                app.Run();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
            finally
            {
                if (OperatingSystem.IsWindows() && !Console.IsInputRedirected)
                    Console.ReadKey();
            }
        }
        public static WebApplication CreateWebApplication(string[] args)
        {
            var contentRoot = AppContext.BaseDirectory;
            var wwwrootPath = Path.Combine(contentRoot, "wwwroot");
            var hasWwwroot = Directory.Exists(wwwrootPath);

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = hasWwwroot ? contentRoot : Directory.GetCurrentDirectory(),
                WebRootPath = hasWwwroot ? wwwrootPath : "wwwroot",
            });

            var campuszaUrls = CampuszaUrls.Load();
            var envUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
            if (string.IsNullOrWhiteSpace(envUrls))
                campuszaUrls.BindKestrel(builder);
            else
                Console.WriteLine($"Listening on ASPNETCORE_URLS: {envUrls.Trim()}");

            var serverApiBase = campuszaUrls.ResolveServerApiBaseUrl();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApplicationSettings:baseUrl"] = serverApiBase,
            });
            Console.WriteLine($"  apiBaseUrl (server): {serverApiBase}");

            builder.Services.Configure<ApplicationEnvironment>(builder.Configuration.GetSection("ApplicationSettings"));
            var appSettings = builder.Configuration.GetSection("ApplicationSettings").Get<ApplicationEnvironment>();
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            // Resolve log4net.config next to the app so it works whatever the working directory is (systemd, IIS, dev).
            var log4netConfig = Path.Combine(AppContext.BaseDirectory, "log4net.config");
            builder.Logging.AddLog4Net(File.Exists(log4netConfig) ? log4netConfig : "log4net.config");

            builder.Services.AddScoped<Campusza.Filters.BaseUrlViewDataFilter>();
            builder.Services.AddControllersWithViews(options =>
            {
                // Add base URL filter to inject base URL into all views
                options.Filters.AddService<Campusza.Filters.BaseUrlViewDataFilter>();
            }).AddJsonOptions(jsonOptions =>
            {
                jsonOptions.JsonSerializerOptions.PropertyNamingPolicy = null;
            });

            builder.Services.AddControllers();
            builder.Services.AddEndpointsApiExplorer();
            
            // Add CORS services
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("AllowSpecificOrigins", policy =>
                {
                    policy.WithOrigins(
                            "http://localhost:3000",      // React development server
                            "http://localhost:8080",      // Your current server port
                            "http://localhost:8087",      // school-hub Vite dev (npm run dev)
                            "http://localhost:4200",      // local SPA dev
                            "http://localhost:5052",      // Local API + SPA same host
                            "http://192.168.29.69:8080",  // Your current network IP
                            "http://192.168.31.122:8080", // Your network IP
                            "https://localhost:7117",  // Production domain
                            "https://appointza.com" ,      // Production domain without www
                            "http://localhost:5117",
                            "http://localhost:5050"
                        )
                        .AllowAnyMethod()
                        .AllowAnyHeader()
                        .AllowCredentials(); // Allow cookies and authentication headers
                });
            });
            
            // Add health checks (Npgsql registration throws if connection string is null)
            var healthChecks = builder.Services.AddHealthChecks();
            var dbConnection = builder.Configuration.GetConnectionString("Campusza");
            if (string.IsNullOrWhiteSpace(dbConnection))
                dbConnection = Environment.GetEnvironmentVariable("CAMPUSZA_DB_CONNECTION");
            if (string.IsNullOrWhiteSpace(dbConnection))
                dbConnection = appSettings?.postgresqlconnection;
            if (!string.IsNullOrWhiteSpace(dbConnection))
                healthChecks.AddNpgSql(dbConnection, name: "postgresql");
            // Redis is optional: only check it (and use it as the cache) when a connection string is configured.
            // Without this guard /health returned 503 on servers that do not run Redis.
            var redisConnection = appSettings?.redis?.connection_string;
            var redisConfigured = !string.IsNullOrWhiteSpace(redisConnection);
            if (redisConfigured)
                healthChecks.AddRedis(redisConnection!, name: "redis");
            
            // Add caching services. SizeLimit keeps school-data and auth entries bounded.
            builder.Services.AddMemoryCache(options =>
            {
                options.SizeLimit = 20_000;
                options.CompactionPercentage = 0.25;
            });
            builder.Services.AddSingleton<Campusza.Services.Campusza.CampuszaCache>();
            if (redisConfigured)
            {
                builder.Services.AddStackExchangeRedisCache(options =>
                {
                    options.Configuration = redisConnection;
                    options.InstanceName = appSettings?.redis?.instance_name ?? "Campusza";
                });
            }
            else
            {
                builder.Services.AddDistributedMemoryCache();
            }

            // Behind nginx: trust X-Forwarded-For / X-Forwarded-Proto from the local proxy only (loopback by default).
            // Extra proxy IPs can be added with ApplicationSettings__knownProxies (comma separated).
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                var extraProxies = builder.Configuration["ApplicationSettings:knownProxies"] ?? "";
                foreach (var raw in extraProxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (System.Net.IPAddress.TryParse(raw, out var ip))
                        options.KnownProxies.Add(ip);
                }
            });

            // Add response compression
            builder.Services.AddResponseCompression();
            builder.Services.AddSwaggerGen(options =>
            {
                //options.CustomSchemaIds(type => type.ToString());
                options.CustomSchemaIds(type => type.FullName.Replace("+", "."));
            });
            builder.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            builder.Services.AddSingleton<AppState>();
            builder.Services.AddScoped<RequestState>();
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
            builder.Services.AddScoped<IDbProvider, PostgreSQLProvider>();
            builder.Services.AddCustomServices();
            var jwtSecret = Campusza.Services.Campusza.CampuszaAuth.ResolveSecret(builder.Configuration, builder.Environment);
            builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = Campusza.Services.Campusza.CampuszaAuth.ValidationParameters(jwtSecret);
                    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            if (string.IsNullOrEmpty(context.Token) &&
                                context.Request.Path.StartsWithSegments("/api/campusza/OrganizationAsset/Download"))
                            {
                                var queryToken = context.Request.Query["access_token"].FirstOrDefault();
                                if (!string.IsNullOrWhiteSpace(queryToken))
                                    context.Token = queryToken;
                            }
                            return Task.CompletedTask;
                        },
                    };
                });
            builder.Services.AddAuthorization();
            builder.Services.Configure<CookiePolicyOptions>(options =>
            {
                options.MinimumSameSitePolicy = SameSiteMode.Unspecified;
                options.OnAppendCookie = cookieContext =>
                    cookieContext.CookieOptions.SameSite = SameSiteMode.None;
                options.OnDeleteCookie = cookieContext =>
                    cookieContext.CookieOptions.SameSite = SameSiteMode.None;
                options.Secure = CookieSecurePolicy.Always; // required for chromium-based browsers

            });
            var app = builder.Build();

            // Must run first so scheme, client IP and HSTS/redirect decisions use the original request.
            app.UseForwardedHeaders();

            var listenPort = CampuszaUrls.PortFromListenUrl(
                Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? campuszaUrls.backendListen);
            Console.WriteLine();
            Console.WriteLine($"Campusza is listening on port {listenPort}.");
            Console.WriteLine($"Open the UI: http://localhost:{listenPort}/");
            Console.WriteLine($"API base: http://localhost:{listenPort}/api");
            Console.WriteLine();

            var browserUrlsPayload = campuszaUrls.ToBrowserPayload();
            app.Use(async (context, next) =>
            {
                if (string.Equals(context.Request.Path.Value, CampuszaUrls.RequestPath, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.Headers.CacheControl = "no-store";
                    await context.Response.WriteAsJsonAsync(browserUrlsPayload);
                    return;
                }
                await next();
            });

            // Enable response compression
            app.UseResponseCompression();
            
            app.Use((context, next) =>
            {
                // Nothing in Campusza is embedded by other sites; only allow same-origin framing.
                context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return next.Invoke();
            });
            
            // Enable CORS - must be placed before other middleware
              app.UseCors(x => x
                .AllowAnyOrigin()
                .AllowAnyMethod()
                .AllowAnyHeader());
            // Swagger (API explorer) only in Development; production does not expose it.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseExceptionHandler("/Home/Error");
            app.UseHsts();
            app.UseCookiePolicy();
            //app.UseHttpsRedirection();
            app.UseMiddleware<ErrorHandlerMiddleware>();
            app.UseWebSockets();
            //app.UseMiddleware<JwtMiddleware>();
            app.UseDefaultFiles();
            app.UseStaticFiles();
            app.UseMiddleware<MobileRedirectMiddleware>();
            app.UseRouting();
            app.UseAuthentication();
            app.UseMiddleware<Campusza.Services.Campusza.CampuszaAuthMiddleware>();
            app.UseAuthorization();
            app.MapControllers();

            // Root "/" is served by MapFallback (wwwroot/index.html) when the SPA is published there.
            // A default Home/Index MVC route is omitted because no HomeController exists in this project.

            // Add health check endpoint
            app.MapHealthChecks("/health");

            // Custom fallback that serves index.html for all non-API, non-MVC routes
            // This ensures React Router can handle client-side routing
            app.MapFallback(async context =>
            {
                var path = context.Request.Path.Value?.ToLower() ?? "";
                
                // Skip fallback for API routes, static files, and health checks
                if (path.StartsWith("/api/") || 
                    path.StartsWith("/swagger") || 
                    path.StartsWith("/health") ||
                    path.StartsWith("/assets/") ||
                    path.StartsWith("/css/") ||
                    path.StartsWith("/js/") ||
                    path.StartsWith("/lib/") ||
                    path.StartsWith("/images/") ||
                    path.StartsWith("/lovable-uploads/") ||
                    path.EndsWith(".js") ||
                    path.EndsWith(".css") ||
                    path.EndsWith(".png") ||
                    path.EndsWith(".jpg") ||
                    path.EndsWith(".svg") ||
                    path.EndsWith(".ico") ||
                    (path.EndsWith(".json") && !path.Equals("/campusza-urls.json", StringComparison.OrdinalIgnoreCase)) ||
                    path.EndsWith(".woff") ||
                    path.EndsWith(".woff2") ||
                    path.EndsWith(".ttf"))
                {
                    context.Response.StatusCode = 404;
                    await context.Response.WriteAsync("Not found");
                    return;
                }
                
                // Check if this is a subdomain pattern request
                var host = context.Request.Host.Host;
               
               
                
             
                    // For non-subdomain patterns (like localhost), serve index.html for React Router
                    var webHostEnvironment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
                    var indexPath = Path.Combine(webHostEnvironment.WebRootPath, "index.html");
                    
                    if (File.Exists(indexPath))
                    {
                        context.Response.ContentType = "text/html";
                        await context.Response.SendFileAsync(indexPath);
                    }
                    else
                    {
                        context.Response.StatusCode = 404;
                        await context.Response.WriteAsync("Page not found");
                    }
                
            });
            return app;
        }
    }
}

