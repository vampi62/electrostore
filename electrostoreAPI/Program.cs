using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Extensions;
using ElectrostoreAPI.Kafka.Producer;
using ElectrostoreAPI.Services.AiChatService;
using ElectrostoreAPI.Services.AiToolExecutorService;
using ElectrostoreAPI.Services.AuthService;
using ElectrostoreAPI.Services.BoxService;
using ElectrostoreAPI.Services.BoxTagService;
using ElectrostoreAPI.Services.CarrierService;
using ElectrostoreAPI.Services.CommandCommentService;
using ElectrostoreAPI.Services.CommandDocumentService;
using ElectrostoreAPI.Services.CommandHistoryService;
using ElectrostoreAPI.Services.CommandItemService;
using ElectrostoreAPI.Services.CommandService;
using ElectrostoreAPI.Services.ConfigService;
using ElectrostoreAPI.Services.CronJobService;
using ElectrostoreAPI.Services.EncryptionService;
using ElectrostoreAPI.Services.EquipementBoxService;
using ElectrostoreAPI.Services.EquipementCommentService;
using ElectrostoreAPI.Services.EquipementDocumentService;
using ElectrostoreAPI.Services.EquipementMaintenanceService;
using ElectrostoreAPI.Services.EquipementService;
using ElectrostoreAPI.Services.EquipementStatusService;
using ElectrostoreAPI.Services.EquipementTagService;
using ElectrostoreAPI.Services.FileService;
using ElectrostoreAPI.Services.ItemBoxService;
using ElectrostoreAPI.Services.ItemDocumentService;
using ElectrostoreAPI.Services.ItemHistoryService;
using ElectrostoreAPI.Services.ItemService;
using ElectrostoreAPI.Services.ItemTagService;
using ElectrostoreAPI.Services.JwiService;
using ElectrostoreAPI.Services.LedService;
using ElectrostoreAPI.Services.LedstoreFirmwareService;
using ElectrostoreAPI.Services.LlmChatService;
using ElectrostoreAPI.Services.ProjectCommentService;
using ElectrostoreAPI.Services.ProjectDocumentService;
using ElectrostoreAPI.Services.ProjectItemService;
using ElectrostoreAPI.Services.ProjectProjectTagService;
using ElectrostoreAPI.Services.ProjectService;
using ElectrostoreAPI.Services.ProjectStatusService;
using ElectrostoreAPI.Services.ProjectTagService;
using ElectrostoreAPI.Services.SessionService;
using ElectrostoreAPI.Services.StoreService;
using ElectrostoreAPI.Services.StoreTagService;
using ElectrostoreAPI.Services.StoreUpdateService;
using ElectrostoreAPI.Services.TagService;
using ElectrostoreAPI.Services.UserPushSubscriptionService;
using ElectrostoreAPI.Services.UserService;
using ElectrostoreAPI.Services.ValidateStoreService;
using ElectrostoreAPI.Services.StatusService;
using ElectrostoreAPI.Services.SttService;
using ElectrostoreAPI.Services.JwtService;
using ElectrostoreAPI.Services.ZoneService;
using ElectrostoreAPI.Grpc.Services;
using ElectrostoreAPI.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.OpenApi;
using Minio;
using MQTTnet;
using System.Text;
using VaultSharp;
using VaultSharp.V1.AuthMethods.Token;

namespace ElectrostoreAPI;

public partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        LoadKafkaNativeLibrary();
        ConfigureConfiguration(builder);
        ConfigureVault(builder);
        ConfigureLogging(builder);

        FieldLengths.Initialize(builder.Configuration);

        var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings
        {
            Key = "default_key_value",
            Issuer = "default_issuer_value",
            Audience = "default_audience_value"
        };
        var key = jwtSettings.GetSigningKey();

        AddScopes(builder);

        builder.Services.AddHttpContextAccessor();

        ConfigureControllers(builder);

        builder.Services.AddAutoMapper(cfg => cfg.AddMaps(typeof(Program).Assembly));
        builder.Services.AddEndpointsApiExplorer();
        ConfigureSwagger(builder);

        builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));
        ConfigureHttpClients(builder);

        // gRPC server
        builder.Services.AddGrpc(options =>
        {
            //options.Interceptors.Add<AuthInterceptor>();
            options.MaxReceiveMessageSize = 100 * 1024 * 1024; // 100 MB
        });
        // Optional: CRON, NOTIF and WORKER must then present a certificate issued by the private CA on the gRPC endpoint
        builder.AddMtlsGrpcServer();

        builder.Logging.AddFilter("LuckyPennySoftware.AutoMapper.License", LogLevel.None);

        AddAuthentication(builder, key);

        var app = builder.Build();
        app.Services.GetService<MtlsCertificates>()?.LogStatus(app.Logger);
        ConfigurePipeline(app);

        // Skipped when generating the OpenAPI doc via the Swashbuckle CLI (dotnet swagger tofile),
        // which executes Main() up to app.Run() for real and would otherwise require a live database.
        if (!builder.Configuration.GetValue<bool>("SwaggerGeneration"))
        {
            InitializeExternalConnections(app);
            InitializeDatabase(app);
        }

        app.Run();
    }

    private static void ConfigureControllers(WebApplicationBuilder builder)
    {
        builder.Services.AddControllers(options => { options.Filters.Add(new AuthorizeFilter()); })
            // Invalid model state response factory
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = BuildInvalidModelStateResponse;
            });
    }

    private static IActionResult BuildInvalidModelStateResponse(ActionContext context)
    {
        var validationErrors = context.ModelState
            .Where(ms => ms.Value != null && ms.Value.Errors.Count > 0)
            .Select(kvp => new
            {
                Field = kvp.Key,
                Errors = kvp.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message ?? "Invalid value" : e.ErrorMessage).ToArray()
            })
            .ToList();
        // if first error contain "JSON deserialization"
        // this issue comes from a bad JSON format in the request body
        // so we search in the error the missing field (found after ":" and separate by ";") and return a specific message with it
        if (validationErrors.Count > 0 && validationErrors[0].Errors.Any(e => e.Contains("JSON deserialization", StringComparison.OrdinalIgnoreCase)))
        {
            var missingsField = validationErrors[0].Errors
                .Where(e => e.Contains("JSON deserialization", StringComparison.OrdinalIgnoreCase))
                .SelectMany(e =>
                {
                    var parts = e.Split([':', ';']);
                    if (parts.Length > 1)
                    {
                        return parts.Skip(1).Select(p => p.Trim());
                    }
                    return [];
                })
                .ToList();
            var errorMessage = "Malformed JSON request body.";
            var ex = new { error = errorMessage, details = $"Please check the format of the following field(s): {string.Join(", ", missingsField)}" };
            return new BadRequestObjectResult(ex);
        }
        else if (validationErrors.Count != 0)
        {
            var ex = new { error = "Validation Failed", details = validationErrors };
            return new BadRequestObjectResult(ex);
        }

        return new BadRequestResult();
    }

    private static void ConfigureSwagger(WebApplicationBuilder builder)
    {
        builder.Services.AddSwaggerGen(c =>
        {
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\""
            });
            c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "ElectroStore API", Version = "v1" });
            c.OperationFilter<AddTotalCountHeaderFilter>();
        });
    }

    private static void ConfigureHttpClients(WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient();

        builder.Services.AddHttpClient(LlmChatService.HttpClientName, client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(
                builder.Configuration.GetValue<string>("Llm:BaseUrl") ?? throw new InvalidOperationException("Llm:BaseUrl configuration is missing.")));
            client.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue<int?>("Llm:TimeoutSeconds") ?? 300);
        });
        builder.Services.AddHttpClient(SttService.HttpClientName, client =>
        {
            client.BaseAddress = new Uri(EnsureTrailingSlash(
                builder.Configuration.GetValue<string>("Stt:BaseUrl") ?? throw new InvalidOperationException("Stt:BaseUrl configuration is missing.")));
        });
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        // if S3 is not enabled create the required directories
        if (!app.Configuration.GetSection("S3:Enable").Get<bool>())
        {
            app.UseStaticFiles();
            CreateRequiredDirectories();
        }

        app.UseMiddleware<RequestLoggingMiddleware>();

        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        });
        app.UseCors("CorsPolicy");

        app.UseAuthentication();

        app.UseAuthorization();

        app.UseMiddleware<ExceptionsHandler>();

        app.MapGrpcService<CommandsGrpcService>();
        app.MapGrpcService<ConfigGrpcService>();
        app.MapGrpcService<CronJobsGrpcService>();
        app.MapGrpcService<ItemsGrpcService>();
        app.MapGrpcService<ItemsHistoryGrpcService>();
        app.MapGrpcService<StoreMqttGrpcService>();
        app.MapGrpcService<UsersGrpcService>();

        MapHealthEndpoint(app);

        app.MapControllers();
    }

    private static void LoadKafkaNativeLibrary()
    {
        // Load the native librdkafka library for Confluent.Kafka on Alpine Linux; not present outside that container (e.g. CI test runs)
        const string alpineLibrdkafkaPath = "/usr/lib/librdkafka.so.1";
        if (File.Exists(alpineLibrdkafkaPath))
        {
            Confluent.Kafka.Library.Load(alpineLibrdkafkaPath);
        }
    }

    private static void ConfigureLogging(WebApplicationBuilder builder)
    {
        builder.Logging.AddSimpleConsole(options =>
        {
            options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
            options.SingleLine = true;
        });
    }

    private static void ConfigureConfiguration(WebApplicationBuilder builder)
    {
        builder.Configuration.AddJsonFile("config/appsettings.json", optional: false, reloadOnChange: true);
        if (builder.Environment.IsDevelopment())
        {
            builder.Configuration.AddJsonFile("config/appsettings.Development.json", optional: true, reloadOnChange: true);
        }
    }

    private static void ConfigureVault(WebApplicationBuilder builder)
    {
        if (!builder.Configuration.GetSection("Vault:Enable").Get<bool>())
        {
            return;
        }

        var authMethod = new TokenAuthMethodInfo(builder.Configuration.GetSection("Vault:Token").Value);
        var vaultConfig = new VaultClientSettings(builder.Configuration.GetSection("Vault:Addr").Value, authMethod);
        builder.Services.AddSingleton<IVaultClient>(new VaultClient(vaultConfig));
        builder.Configuration.AddVaultConfiguration();
    }

    private static void MapHealthEndpoint(WebApplication app)
    {
        app.MapGet("/health", (IConfiguration config) =>
            Results.Ok(new
            {
                status = config.GetValue<bool>("DemoMode") ? "demo" : "healthy"
            })).AllowAnonymous();
    }

    private static void AddAuthentication(WebApplicationBuilder builder, byte[] key)
    {
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    ValidateIssuer = false,
                    ValidateAudience = false
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var jwiService = context.HttpContext.RequestServices.GetRequiredService<IJwiService>();
                        if (context.SecurityToken is not JsonWebToken token)
                        {
                            context.Fail("Token is invalid");
                        }
                        else
                        {
                            var roleClaim = token.Claims.FirstOrDefault(x => x.Type == "role" && (x.Value == "access" || x.Value == "refresh"));
                            if (roleClaim is null)
                            {
                                context.Fail("Token is invalid");
                            }
                            else if (jwiService.IsRevoked(token.Id, roleClaim.Value))
                            {
                                context.Fail("Token is revoked");
                            }
                        }
                        return Task.CompletedTask;
                    }
                };
            });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("RefreshToken", policy =>
                policy.RequireRole("refresh"))
            .AddPolicy("AccessToken", policy =>
                policy.RequireRole("access"));

        builder.Services.AddCors(options =>
        {
            options.AddPolicy("CorsPolicy",
                cors =>
                {
                    var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
                    cors.WithOrigins(allowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                });
        });
    }

    private static void AddScopes(WebApplicationBuilder builder)
    {
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
            options.UseMySql(builder.Configuration.GetConnectionString("DefaultConnection"),
                new MySqlServerVersion(new Version(11, 4, 7)),
                mySqlOptions => mySqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 10,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null)
            )
        );
        builder.Services.AddSingleton<IMqttClient>(sp =>
        {
            var factory = new MqttClientFactory();
            return factory.CreateMqttClient();
        });
        builder.Services.AddSingleton(sp =>
        {
            var mqttOptionsBuilder = new MqttClientOptionsBuilder()
                .WithClientId(builder.Configuration.GetSection("MQTT:ClientId").Value)
                .WithTcpServer(builder.Configuration.GetSection("MQTT:Server").Value, builder.Configuration.GetSection("MQTT:Port").Get<int>())
                .WithCredentials(builder.Configuration.GetSection("MQTT:Username").Value, builder.Configuration.GetSection("MQTT:Password").Value)
                .WithCleanSession();
            // Optional: TLS is only needed when the broker is reached through an untrusted network
            // (e.g. behind a Traefik TCP/TLS router). The server certificate is validated against the system store.
            if (builder.Configuration.GetSection("MQTT:Tls").Get<bool>())
            {
                mqttOptionsBuilder.WithTlsOptions(o => o.UseTls());
            }
            return mqttOptionsBuilder.Build();
        });
        if (builder.Configuration.GetSection("S3:Enable").Get<bool>())
        {
            builder.Services.AddSingleton<IMinioClient>(sp =>
            {
                var minioClient = new MinioClient()
                    .WithEndpoint(builder.Configuration.GetSection("S3:Endpoint").Value ?? "localhost:9000")
                    .WithCredentials(
                        builder.Configuration.GetSection("S3:AccessKey").Value ?? "minioadmin",
                        builder.Configuration.GetSection("S3:SecretKey").Value ?? "minioadmin")
                    .WithRegion(builder.Configuration.GetSection("S3:Region").Value ?? "us-east-1")
                    .WithSSL(builder.Configuration.GetSection("S3:Secure").Get<bool>())
                    .Build();
                return minioClient;
            });
        }
        builder.Services.AddSingleton<IFileService, FileService>();
        builder.Services.AddSingleton<IKafkaProducerService, KafkaProducerService>();
        builder.Services.AddSingleton<IJwtService, JwtService>();
        builder.Services.AddSingleton<ISessionService, SessionService>();
        builder.Services.AddScoped<IAiChatService, AiChatService>();
        builder.Services.AddScoped<IAiToolExecutorService, AiToolExecutorService>();
        builder.Services.AddScoped<IAuthService, AuthService>();
        builder.Services.AddScoped<IBoxService, BoxService>();
        builder.Services.AddScoped<IBoxTagService, BoxTagService>();
        builder.Services.AddScoped<ICarrierService, CarrierService>();
        builder.Services.AddScoped<ICommandCommentService, CommandCommentService>();
        builder.Services.AddScoped<ICommandDocumentService, CommandDocumentService>();
        builder.Services.AddScoped<ICommandHistoryService, CommandHistoryService>();
        builder.Services.AddScoped<ICommandItemService, CommandItemService>();
        builder.Services.AddScoped<ICommandService, CommandService>();
        builder.Services.AddScoped<IConfigService, ConfigService>();
        builder.Services.AddScoped<ICronJobService, CronJobService>();
        builder.Services.AddScoped<IEncryptionService, EncryptionService>();
        builder.Services.AddScoped<IEquipementBoxService, EquipementBoxService>();
        builder.Services.AddScoped<IEquipementCommentService, EquipementCommentService>();
        builder.Services.AddScoped<IEquipementDocumentService, EquipementDocumentService>();
        builder.Services.AddScoped<IEquipementMaintenanceService, EquipementMaintenanceService>();
        builder.Services.AddScoped<IEquipementService, EquipementService>();
        builder.Services.AddScoped<IEquipementStatusService, EquipementStatusService>();
        builder.Services.AddScoped<IEquipementTagService, EquipementTagService>();
        builder.Services.AddScoped<IItemBoxService, ItemBoxService>();
        builder.Services.AddScoped<IItemDocumentService, ItemDocumentService>();
        builder.Services.AddScoped<IItemHistoryService, ItemHistoryService>();
        builder.Services.AddScoped<IItemService, ItemService>();
        builder.Services.AddScoped<IItemTagService, ItemTagService>();
        builder.Services.AddScoped<ILedService, LedService>();
        builder.Services.AddScoped<ILedstoreFirmwareService, LedstoreFirmwareService>();
        builder.Services.AddScoped<ILlmChatService, LlmChatService>();

        builder.Services.AddScoped<IProjectCommentService, ProjectCommentService>();
        builder.Services.AddScoped<IProjectDocumentService, ProjectDocumentService>();
        builder.Services.AddScoped<IProjectItemService, ProjectItemService>();
        builder.Services.AddScoped<IProjectProjectTagService, ProjectProjectTagService>();
        builder.Services.AddScoped<IProjectService, ProjectService>();
        builder.Services.AddScoped<IProjectStatusService, ProjectStatusService>();
        builder.Services.AddScoped<IProjectTagService, ProjectTagService>();
        builder.Services.AddScoped<IStoreService, StoreService>();
        builder.Services.AddScoped<IStoreTagService, StoreTagService>();
        builder.Services.AddScoped<IStoreUpdateService, StoreUpdateService>();
        builder.Services.AddScoped<ISttService, SttService>();
        builder.Services.AddScoped<ITagService, TagService>();
        builder.Services.AddScoped<IUserPushSubscriptionService, UserPushSubscriptionService>();
        builder.Services.AddScoped<IUserService, UserService>();
        builder.Services.AddScoped<IValidateStoreService, ValidateStoreService>();
        builder.Services.AddScoped<IJwiService, JwiService>();
        builder.Services.AddScoped<IStatusService, StatusService>();
        builder.Services.AddScoped<IZoneService, ZoneService>();
    }

    private static string EnsureTrailingSlash(string url)
    {
        return url.EndsWith('/') ? url : url + "/";
    }

    private static void CreateRequiredDirectories()
    {
        if (!Directory.Exists("wwwroot/commandDocuments"))
        {
            Directory.CreateDirectory("wwwroot/commandDocuments");
        }

        if (!Directory.Exists("wwwroot/equipementDocuments"))
        {
            Directory.CreateDirectory("wwwroot/equipementDocuments");
        }
        if (!Directory.Exists("wwwroot/equipementImages"))
        {
            Directory.CreateDirectory("wwwroot/equipementImages");
        }
        if (!Directory.Exists("wwwroot/equipementImagesThumbnails"))
        {
            Directory.CreateDirectory("wwwroot/equipementImagesThumbnails");
        }

        if (!Directory.Exists("wwwroot/itemDocuments"))
        {
            Directory.CreateDirectory("wwwroot/itemDocuments");
        }
        if (!Directory.Exists("wwwroot/itemImages"))
        {
            Directory.CreateDirectory("wwwroot/itemImages");
        }
        if (!Directory.Exists("wwwroot/itemImagesThumbnails"))
        {
            Directory.CreateDirectory("wwwroot/itemImagesThumbnails");
        }

        if (!Directory.Exists("wwwroot/projectDocuments"))
        {
            Directory.CreateDirectory("wwwroot/projectDocuments");
        }

        if (!Directory.Exists("wwwroot/zoneImages"))
        {
            Directory.CreateDirectory("wwwroot/zoneImages");
        }
        if (!Directory.Exists("wwwroot/zoneImagesThumbnails"))
        {
            Directory.CreateDirectory("wwwroot/zoneImagesThumbnails");
        }
    }

    private static void InitializeExternalConnections(WebApplication app)
    {
        using var serviceScope = app.Services.CreateScope();
        var logger = serviceScope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        var maxAttempts = app.Configuration.GetValue<int?>("Startup:MaxRetryAttempts") ?? 10;
        var retryDelay = TimeSpan.FromSeconds(app.Configuration.GetValue<int?>("Startup:RetryDelaySeconds") ?? 5);

        var context = serviceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        RetryStartup("MariaDB", logger, maxAttempts, retryDelay, () =>
        {
            if (!context.Database.CanConnect())
            {
                throw new InvalidOperationException("Database is not reachable yet.");
            }
        });

        var mqttClient = serviceScope.ServiceProvider.GetRequiredService<IMqttClient>();
        var mqttOptions = serviceScope.ServiceProvider.GetRequiredService<MqttClientOptions>();
        RetryStartup("MQTT broker", logger, maxAttempts, retryDelay, () =>
        {
            mqttClient.ConnectAsync(mqttOptions).GetAwaiter().GetResult();
        });

        if (app.Configuration.GetSection("S3:Enable").Get<bool>())
        {
            var minioClient = serviceScope.ServiceProvider.GetRequiredService<IMinioClient>();
            RetryStartup("S3 storage", logger, maxAttempts, retryDelay, () =>
            {
                minioClient.ListBucketsAsync().GetAwaiter().GetResult();
            });
        }
    }

    private static void RetryStartup(string dependencyName, ILogger logger, int maxAttempts, TimeSpan delay, Action action)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex)
            {
                if (attempt == maxAttempts)
                {
                    logger.LogError(ex, "Could not reach {Dependency} after {Attempts} attempt(s). Giving up.", dependencyName, attempt);
                    throw;
                }
                logger.LogWarning(ex, "Could not reach {Dependency} (attempt {Attempt}/{MaxAttempts}). Retrying in {Delay}s...", dependencyName, attempt, maxAttempts, delay.TotalSeconds);
                Thread.Sleep(delay);
            }
        }
    }

    private static void InitializeDatabase(WebApplication app)
    {
        using var serviceScope = app.Services.CreateScope();
        var context = serviceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // check if the database is up to date with the migrations
        var pendingMigrations = context.Database.GetPendingMigrations();
        if (pendingMigrations.Any())
        {
            context.Database.Migrate();
        }
        // check if the database is empty
        if (!context.Users.Any())
        {
            var userService = serviceScope.ServiceProvider.GetRequiredService<IUserService>();
            userService.CreateFirstAdminUser(new CreateUserDto
            {
                name_user = "Admin",
                firstname_user = "Admin",
                email_user = "admin@localhost.local",
                password_user = "Admin@1234",
                role_user = UserRole.Admin
            }).Wait();
        }
        // add default cronjob for tracking request processing if not exists
        if (!context.CronJobs.Any(c => c.name_cronjob == "ProcessTrackingRequests"))
        {
            var cronJobService = serviceScope.ServiceProvider.GetRequiredService<ICronJobService>();
            var createCronJobDto = new CreateCronJobDto
            {
                name_cronjob = "ProcessTrackingRequests",
                cron_expression_cronjob = "*/15 * * * ?",
                is_enabled = true,
                action_cronjob = CronJobAction.PackageTracking,
            };
            cronJobService.CreateCronJob(createCronJobDto).Wait();
        }
        // add default cronjob for the weekly item movement report if not exists
        if (!context.CronJobs.Any(c => c.name_cronjob == "WeeklyItemMovementReport"))
        {
            var cronJobService = serviceScope.ServiceProvider.GetRequiredService<ICronJobService>();
            var createCronJobDto = new CreateCronJobDto
            {
                name_cronjob = "WeeklyItemMovementReport",
                cron_expression_cronjob = "0 8 ? * MON",
                is_enabled = true,
                action_cronjob = CronJobAction.WeeklyItemMovementReport,
                // use_last_run: cover the period since this cron job's own previous run rather than
                // a fixed window, so several such jobs can later run on different schedules and each
                // report exactly its own interval; "days" is only the first-run fallback (no history yet).
                params_cronjob = "{\"use_last_run\":true,\"days\":7}",
            };
            cronJobService.CreateCronJob(createCronJobDto).Wait();
        }
        // add default cronjob for the stock low alert if not exists
        if (!context.CronJobs.Any(c => c.name_cronjob == "StockLowAlert"))
        {
            var cronJobService = serviceScope.ServiceProvider.GetRequiredService<ICronJobService>();
            var createCronJobDto = new CreateCronJobDto
            {
                name_cronjob = "StockLowAlert",
                cron_expression_cronjob = "0 9 * * ?",
                is_enabled = true,
                action_cronjob = CronJobAction.StockLowAlert,
                // only_recent_changes + use_last_run: notify only about items that dropped below
                // their threshold since the previous run, instead of re-sending the same full list
                // of low-stock items every day; "days" is only the first-run fallback.
                params_cronjob = "{\"only_recent_changes\":true,\"use_last_run\":true,\"days\":1}",
            };
            cronJobService.CreateCronJob(createCronJobDto).Wait();
        }
    }
}
