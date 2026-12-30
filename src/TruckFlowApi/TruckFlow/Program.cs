using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TruckFlow.Application;
using TruckFlow.Application.Sefaz;
using TruckFlow.Configuration;
using TruckFlow.Domain.Contracts;
using TruckFlow.Domain.Entities;
using TruckFlow.Extensions.Agendamento;
using TruckFlow.Extensions.CheckInQr;
using TruckFlow.Extensions.AppMobile;
using TruckFlow.Extensions.Audit;
using TruckFlow.Extensions.Auth;
using TruckFlow.Extensions.Conferencia;
using TruckFlow.Extensions.Cors;
using TruckFlow.Extensions.Geocoding;
using TruckFlow.Extensions.Dashboard;
using TruckFlow.Extensions.Empresa;
using TruckFlow.Extensions.Fornecedor;
using TruckFlow.Extensions.Grade;
using TruckFlow.Extensions.Guards;
using TruckFlow.Extensions.Health;
using TruckFlow.Extensions.ItemPlanejamento;
using TruckFlow.Extensions.LocalDescarga;
using TruckFlow.Extensions.Motorista;
using TruckFlow.Extensions.NotaFiscal;
using TruckFlow.Extensions.Notificacao;
using TruckFlow.Extensions.Produto;
using TruckFlow.Extensions.Relatorio;
using TruckFlow.Extensions.RateLimiting;
using TruckFlow.Extensions.Recebimento;
using TruckFlow.Extensions.RecebimentoEvento;
using TruckFlow.Extensions.Saas;
using TruckFlow.Extensions.UnidadeEntrega;
using TruckFlow.Extensions.UserContext;
using TruckFlow.Filters;
using TruckFlow.Middlewares;
using TruckFlowApi.Infra.Database;
using TruckFlowApi.Infra.Database.Interceptors;
using TruckFlow.Extensions.Email;


namespace TruckFlow
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            builder.WebHost.ConfigureKestrel(serverOptions =>
            {
                serverOptions.ListenAnyIP(8080);
            });

            builder.AddSerilogLogging();

            // Add services to the container.

            builder.Services.AddCorsDependency(builder.Configuration);

            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();
            });

            builder.Services.AddProduto();
            builder.Services.AddLocalDescarga();
            builder.Services.AddFornecedor();
            builder.Services.AddPlanejamentoRecebimento();
            builder.Services.AddItemPlanejameto();
            builder.Services.AddUnidadeEntrega();
            builder.Services.AddGrade();
            builder.Services.AddNotaFiscal();
            builder.Services.AddNotificacao();
            builder.Services.AddSefaz(builder.Configuration);
            builder.Services.AddAgendamento();
            builder.Services.AddRelatorio();
            builder.Services.AddUserAuth();
            builder.Services.AddMotorista();
            builder.Services.AddConferencia();
            builder.Services.AddGeocoding(builder.Configuration);
            builder.Services.AddDashboard();
            builder.Services.AddRecebimentoEvento();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<IEmpresaContext, EmpresaContext>();
            builder.Services.AddEmpresa();
            builder.Services.AddUserContext();
            builder.Services.AddSaas();
            builder.Services.AddAudit();
            builder.Services.AddSecurity();
            builder.Services.AddHealthDependency();
            builder.Services.AddEmail(builder.Configuration);
            builder.Services.AddRateLimitingDependency();
            builder.Services.AddAppMobile(builder.Configuration);
            builder.Services.AddCheckInQr(builder.Configuration, builder.Environment);

            builder.Services.AddEndpointsApiExplorer();

            builder.Services.AddSwaggerGen(x =>
            {
                x.OperationFilter<FileUploadOperationFilter>();
                x.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
                    Scheme = "Bearer",
                    BearerFormat = "JWT",
                    In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                    Description = "Cole o token JWT: Bearer {token}"
                });
                x.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
                {
                    {
                        new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                        {
                            Reference = new Microsoft.OpenApi.Models.OpenApiReference
                            {
                                Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                                Id = "Bearer"
                            }
                        },
                        Array.Empty<string>()
                    }
                });
            });

            builder.Services.AddScoped<AuditSaveChangesInterceptor>();
            builder.Services.AddScoped<EmpresaScopedSaveChangesInterceptor>();
            builder.Services.AddScoped<OutboxSaveChangesInterceptor>();

            builder.Services.AddDbContext<AppDbContext>((sp, optionsBuilder) =>
            {
                optionsBuilder
                    .UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
                    .AddInterceptors(
                        sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                        sp.GetRequiredService<EmpresaScopedSaveChangesInterceptor>(),                        sp.GetRequiredService<OutboxSaveChangesInterceptor>(),
                        sp.GetRequiredService<RealtimeNotificationInterceptor>());
            });

            builder.Services.AddIdentity<Usuario, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 10;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();

            builder.AddAuthenticationJwt();
            builder.AddAuthenticationEntraId();
            builder.Services.AddAuthorization();
            builder.Services.AddTransient<RequestLoggingMiddleware>();
            builder.Services.AddScoped<ActionLoggingFilter>();

            builder.Services.AddControllers(options =>
            {
                options.Filters.Add<ActionLoggingFilter>();
            })
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
                });

            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                MigrationLockRunner.MigrateComLock(db);

                scope.ServiceProvider.SeedRolesAsync().GetAwaiter().GetResult();
            }

            app.UseForwardedHeaders();
            app.UseRouting();
            app.UseCors("AllowFrontend");
            app.UseRateLimitingDependency();
            app.UseMiddleware<ExceptionHandlingMiddleware>();
            app.UseMiddleware<RequestLoggingMiddleware>();

            // Configure the HTTP request pipeline.

            app.UseSwagger();
            app.UseSwaggerUI();

            if (!app.Environment.IsDevelopment())
            {
                // /health fica fora do redirect: a sonda local (Docker HEALTHCHECK) nao
                // manda X-Forwarded-Proto, levaria 307 e o curl acusaria saude sem
                // nunca ter tocado a aplicacao.
                app.UseWhen(
                    context => !context.Request.Path.StartsWithSegments(AddHealthDependencyInjection.BasePath),
                    branch => branch.UseHttpsRedirection());
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            app.MapHealthEndpoints();

            if (app.Environment.IsDevelopment())
            {
                app.Run();
            }
            else
            {
                var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
                app.Run($"http://0.0.0.0:{port}");
            }
        }
    }
}
