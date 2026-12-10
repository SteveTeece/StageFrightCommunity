using System.Data.Common;
using System.Globalization;
using CommunityToolkit.Maui;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Maui.LifecycleEvents;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using StageFright.Core;
using StageFright.App.Seeding;
using StageFright.Core.Contracts;
using StageFright.Core.Localization;
using StageFright.Core.Modules.Localization;
using StageFright.Core.Modules.Agm;
using StageFright.Core.Modules.AuditTrail;
using StageFright.Core.Modules.Dashboard;
using StageFright.Core.Modules.Finance;
using StageFright.Core.Modules.Events;
using StageFright.Core.Modules.Members;
using StageFright.Core.Modules.Organisations;
using StageFright.Core.Modules.Rehearsals;
using StageFright.Core.Modules.Settings;
using StageFright.Data;
using StageFright.UI.Modules.Events;
using StageFright.UI.Modules.Finance;
using StageFright.UI.Modules.Members;
using StageFright.UI.Modules.Rehearsals;
using StageFright.UI.Pages.Settings;
using StageFright.Data.PluginData;
using StageFright.Data.Repositories;
using StageFright.Plugins.Contracts;
using StageFright.Reports.Providers;
using StageFright.Reports.Registry;
using StageFright.Reports.Rendering;
using StageFright.UI.Modules.Reports;

namespace StageFright.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var appDataDir = FileSystem.AppDataDirectory;
        var dbPath = Path.Combine(appDataDir, "stagefright.db");
        var logPath = Path.Combine(appDataDir, "logs", "stagefright-.log");
        var pluginsPath = Path.Combine(appDataDir, "Plugins");

        ConfigureSerilog(logPath);

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureLifecycleEvents(ConfigureWindowLifecycle)
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddBlazorBootstrap();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
        builder.Services.AddScoped<IDebugDataSeeder, DebugDataSeeder>();
#endif

        builder.Logging.AddSerilog(dispose: true);

        ConfigureOpenTelemetry(builder.Services);

        var connectionString = $"Data Source={dbPath}";
        builder.Services.AddDbContext<StageFrightDbContext>(opts =>
            opts.UseSqlite(connectionString), ServiceLifetime.Scoped);

        // Singleton diagnostic service must be registered before RunStartupSequence reads it
        var diagnosticService = new StartupDiagnosticService();
        builder.Services.AddSingleton<IStartupDiagnosticService>(diagnosticService);

        RegisterRepositories(builder.Services);
        RegisterCoreServices(builder.Services);

        builder.Services.AddScoped<PluginMigrationRunner>(sp =>
            new PluginMigrationRunner(
                connectionString,
                sp.GetServices<IDataAccessProvider>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PluginMigrationRunner>>()));

        // Plugin discovery must register into the IServiceCollection before the container
        // is built — the built ServiceProvider does not implement IServiceCollection, so
        // registrations attempted afterward are never resolvable (issue #273).
        DiscoverAndRegisterPlugins(builder.Services, pluginsPath);

        // Run startup sequence after the app is built
        var app = builder.Build();

        RunStartupSequence(app.Services, dbPath, connectionString, diagnosticService);

        return app;
    }

    private static void DiscoverAndRegisterPlugins(IServiceCollection services, string pluginsPath)
    {
        // Auto-create Plugins directory (FR-021)
        try
        {
            Directory.CreateDirectory(pluginsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error(ex, "Failed to create Plugins directory at {Path}; plugin discovery skipped", pluginsPath);
            return;
        }

        using var loggerFactory = LoggerFactory.Create(b => b.AddSerilog());
        var logger = loggerFactory.CreateLogger("PluginLoader");
        PluginLoader.DiscoverAndRegister(services, pluginsPath, logger);
    }

    private static void ConfigureSerilog(string logPath)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
            .CreateLogger();
    }

    // The app starts maximised. On Windows the window is created at its centred
    // 1024x768 restore size (App.CreateWindow) and maximised here, once MAUI has applied
    // that size. Mac Catalyst has no maximise call, so App.CreateWindow sizes the window
    // to the display instead; iOS and Android are always full screen.
    private static void ConfigureWindowLifecycle(ILifecycleBuilder events)
    {
#if WINDOWS
        events.AddWindows(windows => windows.OnWindowCreated(window =>
        {
            if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                presenter.Maximize();
        }));
#endif
    }

    private static void ConfigureOpenTelemetry(IServiceCollection services)
    {
        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .AddSource("StageFright.*")
                .AddConsoleExporter())
            .WithMetrics(metrics => metrics
                .AddRuntimeInstrumentation()
                .AddConsoleExporter());
    }

    private static void RegisterRepositories(IServiceCollection services)
    {
        services.AddScoped<IMemberRepository, MemberRepository>();
        services.AddScoped<ICommitteePositionRecordRepository, CommitteePositionRecordRepository>();
        services.AddScoped<IAgmRepository, AgmRepository>();
        services.AddScoped<IAgmAttendanceRepository, AgmAttendanceRepository>();
        services.AddScoped<ICommitteeOfficeHolderTypeRepository, CommitteeOfficeHolderTypeRepository>();
        services.AddScoped<ICommitteeTermRepository, CommitteeTermRepository>();
        services.AddScoped<IRehearsalRepository, RehearsalRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IEventTypeRepository, EventTypeRepository>();
        services.AddScoped<IParticipationRepository, ParticipationRepository>();
        services.AddScoped<IFeeRepository, FeeRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IGLRepository, GLRepository>();
        services.AddScoped<IJournalEntryRepository, JournalEntryRepository>();
        // Spec 032 US3: ExpensePaymentService / IncomeEntryService validate the optional organisation link.
        services.AddScoped<IExternalOrganisationRepository, ExternalOrganisationRepository>();
        services.AddScoped<IExternalOrganisationContactRepository, ExternalOrganisationContactRepository>();
        services.AddScoped<IBankReconciliationRepository, BankReconciliationRepository>();
        // Spec 033: received items awaiting deposit and the deposits that bank them.
        services.AddScoped<IReceivedItemRepository, ReceivedItemRepository>();
        services.AddScoped<IBankDepositRepository, BankDepositRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<IAuditTrailRepository, AuditTrailRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
    }

    private static void RegisterCoreServices(IServiceCollection services)
    {
        // Localization (spec 027): AddLocalization() registers the default
        // ResourceManagerStringLocalizerFactory via TryAdd; the explicit AddSingleton below is a
        // manual decorator registration — it is the LAST IStringLocalizerFactory registration, so
        // it is what every IStringLocalizer<T> (including the AddLocalization()-registered
        // StringLocalizer<T>) resolves, giving every lookup the missing-key logging behaviour
        // (FR-008/FR-009) without needing a third-party DI "Decorate" helper.
        services.AddLocalization();
        services.AddSingleton<IStringLocalizerFactory>(sp =>
            new MissingKeyLoggingLocalizerFactory(
                new ResourceManagerStringLocalizerFactory(
                    sp.GetRequiredService<IOptions<LocalizationOptions>>(),
                    sp.GetRequiredService<ILoggerFactory>()),
                sp.GetRequiredService<ILogger<MissingKeyLoggingLocalizerFactory>>()));
        services.AddScoped<ILocalizer, Localizer>();

        // Display-language resolution (spec 027, US3). The catalog discovers the shipped
        // resource cultures at runtime (FR-011); SystemCultureProvider reads the OS UI culture;
        // LanguageProvider resolves the startup culture — explicit Settings.LanguageCode → OS
        // language → en-AU (FR-023) — and RunStartupSequence applies it before the first render.
        // Constructed via the parameterless ctor explicitly: AddSingleton<TService,TImpl>() would
        // let the container select the (IEnumerable<string>) test-seam ctor and inject an empty
        // sequence, collapsing the shipped list to en-AU only (issue #360).
        services.AddSingleton<ISupportedLanguagesCatalog>(_ => new SupportedLanguagesCatalog());
        services.AddSingleton<ISystemCultureProvider, SystemCultureProvider>();
        services.AddSingleton<ILanguagePreferenceStore, MauiLanguagePreferenceStore>();
        services.AddScoped<ILanguageProvider, LanguageProvider>();

        services.AddScoped<IAuditTrailService, AuditTrailService>();
        services.AddScoped<ISetupService, SetupService>();
        services.AddSingleton<IDeviceThemePreferenceProvider, MauiDeviceThemePreferenceProvider>();
        services.AddScoped<AccountNumberAssignmentService>();

        // Settings service
        services.AddScoped<ISettingsService, SettingsService>();

        // Members module (Phase 4 + 15)
        services.AddScoped<AgeCalculationService>();
        services.AddScoped<MemberValidationService>();
        services.AddScoped<IMemberService, MemberService>();
        services.AddScoped<ICommitteeService, CommitteeService>();
        services.AddScoped<ICommitteeOfficeHolderTypeService, CommitteeOfficeHolderTypeService>();
        services.AddScoped<IAgmService, AgmService>();
        services.AddScoped<IAgmAttendanceSheetService, AgmAttendanceSheetService>();
        services.AddScoped<IAgmAttendanceSheetPdfRenderer, AgmAttendanceSheetPdfRenderer>();
        services.AddScoped<IAgmResultsPdfRenderer, AgmResultsPdfRenderer>();

        // Rehearsals module (Phase 5)
        services.AddScoped<IRehearsalService, RehearsalService>();
        services.AddScoped<IAttendanceService, AttendanceService>();
        services.AddScoped<IAttendanceRollService, AttendanceRollService>();
        services.AddScoped<IAttendanceRollPdfRenderer, AttendanceRollPdfRenderer>();

        // Events module (Phase 12)
        services.AddScoped<IEventTypeService, EventTypeService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IEventAttendanceSheetService, EventAttendanceSheetService>();
        services.AddScoped<IEventAttendanceSheetPdfRenderer, EventAttendanceSheetPdfRenderer>();
        services.AddScoped<ICombinedEventListService, CombinedEventListService>();

        // Finance module (Phase 6 + 9)
        // Closed-period lock (spec 028, US6): GLRepository consults this at the GL choke point
        // to reject a back-dated posting into a reported prior period.
        services.AddScoped<IClosedPeriodGuard, ClosedPeriodGuard>();
        services.AddScoped<IFeeService, FeeService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IReactivationForgivenessService, ReactivationForgivenessService>();
        services.AddScoped<IMemberBalanceService, MemberBalanceService>();
        services.AddScoped<IFinanceSummaryService, FinanceSummaryService>();
        services.AddScoped<IIncomeEntryService, IncomeEntryService>();

        // Finance expansion — posting engine + money-out workflows (spec 002 US2)
        services.AddScoped<IExpensePaymentService, ExpensePaymentService>();
        // Spec 032: the finance organisation pickers, the History tab and the DEBUG seeder's
        // organisations and contacts. The Organisations menu provider is registered with the
        // other menu providers below.
        services.AddScoped<ExternalOrganisationValidationService>();
        services.AddScoped<IExternalOrganisationService, ExternalOrganisationService>();
        services.AddScoped<IExternalOrganisationContactService, ExternalOrganisationContactService>();
        services.AddScoped<IOrganisationHistoryService, OrganisationHistoryService>();
        // Spec 033: deposits, cash withdrawals, reversals and the Banking history.
        services.AddScoped<IBankingService, BankingService>();
        services.AddScoped<IGeneralJournalService, GeneralJournalService>();
        services.AddScoped<IOpeningBalanceService, OpeningBalanceService>();

        // Finance expansion — bank reconciliation (spec 002 US3)
        services.AddScoped<IBankReconciliationService, BankReconciliationService>();

        // Account management module (Phase 7)
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IAccountBalanceService, AccountBalanceService>();
        services.AddScoped<ISystemAccountNameService, SystemAccountNameService>();

        // Dashboard service (Phase 8)
        services.AddScoped<IDashboardService, DashboardService>();

        // Menu and dashboard providers
        services.AddSingleton<IMenuItemProvider, DashboardMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, MemberMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, OrganisationsMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, RehearsalMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, EventsMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, FinanceMenuItemProvider>();
        services.AddScoped<IDashboardTileProvider, MembersDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, RehearsalsDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, EventsDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, FinanceDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, CashFlowDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, OutstandingBalancesDashboardTileProvider>();
        services.AddScoped<IDashboardTileProvider, AttendanceTrendDashboardTileProvider>();

        // Backup service (Phase 13)
        services.AddScoped<IBackupRepository, BackupRepository>();
        services.AddScoped<IBackupService, BackupService>();
        // Settings → About → Erase all data: deletes and recreates the database.
        services.AddScoped<IDatabaseResetRepository, DatabaseResetRepository>();
        services.AddScoped<IDatabaseResetService, DatabaseResetService>();
        // Backup destination + recovery-copy seams (spec 030) — platform-backed, registered as
        // singletons like ILanguagePreferenceStore / IDeviceThemePreferenceProvider.
        services.AddSingleton<IRecoveryCopyStore, MauiRecoveryCopyStore>();
        services.AddSingleton<IBackupDestinationPicker, MauiBackupDestinationPicker>();

        // Reports module (Phase 10 + 11)
        services.AddScoped<IReportProvider, IncomeStatementReportProvider>();
        services.AddScoped<IReportProvider, ChartOfAccountsReportProvider>();
        services.AddScoped<IReportProvider, TrialBalanceReportProvider>();
        services.AddScoped<IReportProvider, AccountRegisterReportProvider>();
        services.AddScoped<IReportProvider, MemberAccountSummaryReportProvider>();
        services.AddScoped<IReportProvider, MemberListReportProvider>();
        services.AddScoped<IReportProvider, CommitteeReportProvider>();
        services.AddScoped<IBankReconciliationReportBuilder, BankReconciliationReportBuilder>();
        services.AddScoped<IReportProvider, BankDepositsReportProvider>();
        services.AddScoped<IBankDepositReportBuilder, BankDepositReportBuilder>();
        services.AddScoped<IReportProvider, TaxSummaryReportProvider>();
        services.AddScoped<IReportProvider, BalanceSheetReportProvider>();
        services.AddScoped<IReportProvider, GeneralLedgerReportProvider>();
        services.AddScoped<IReportProviderRegistry, ReportProviderRegistry>();
        services.AddScoped<IPdfReportRenderer, PdfReportRenderer>();
        services.AddScoped<ICsvReportExporter, CsvReportExporter>();
        services.AddScoped<IMenuItemProvider, ReportMenuItemProvider>();
        services.AddSingleton<IMenuItemProvider, SettingsMenuItemProvider>();
    }

    private static void RunStartupSequence(IServiceProvider services, string dbPath, string connectionString, StartupDiagnosticService diagnosticService)
    {
        // Wire the static enum-display resolver to the composition root's decorated factory so
        // LocalizeEnum() (FR-024) can render an enum without every call site injecting a
        // localizer just to display one (spec 027).
        EnumLocalizationExtensions.UseFactory(services.GetRequiredService<IStringLocalizerFactory>());

        // Run core EF Core migration + startup tasks
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StageFrightDbContext>();

        try
        {
            db.Database.Migrate();
            Log.Information("Database migration completed. DB path: {DbPath}", dbPath);
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException)
        {
            // Database file is corrupted or inaccessible — record the error so the UI can
            // present recovery options (open file location / create new database) via the
            // StartupError page instead of crashing (FR-T172).
            Log.Error(ex, "Database migration failed due to database error; showing recovery UI. DB path: {DbPath}", dbPath);
            diagnosticService.RecordError(ex, dbPath);
            return;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Database migration failed; application cannot start");
            throw;
        }

        // Apply the resolved display culture before the BlazorWebView first renders (spec 027,
        // US3 / FR-023). Set ONLY the two process-wide globals — deliberately NOT
        // CultureInfo.CurrentCulture / CurrentUICulture. Those are AsyncLocal-backed per-execution-
        // context overrides; one pinned on the startup thread shadows DefaultThreadCurrentUICulture
        // on the renderer's execution context, so a later in-session CultureProvider.Switch (spec
        // 029) updates the globals yet every render keeps reading the pinned startup value until a
        // full process restart (spec 029, the T036 defect). With no override anywhere,
        // CultureInfo.CurrentUICulture reads straight through to DefaultThreadCurrentUICulture on
        // every render — and Switch sets only these same two globals, matching this.
        // LanguageProvider never throws; if anything here fails the process stays on its default
        // culture and startup continues.
        try
        {
            var languageProvider = scope.ServiceProvider.GetRequiredService<ILanguageProvider>();
            var culture = BlockingRunner.Run(() => languageProvider.ResolveStartupCultureAsync());
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Log.Information("Display culture resolved to {Culture}", culture.Name);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to resolve/apply the display culture; continuing on the default culture");
        }

        // Name the built-in system accounts in the display language just applied (issue #394).
        // Also re-applies them after a restore, whose backup may come from another language.
        // The service never throws; a failure leaves the names as they were.
        var systemAccountNames = scope.ServiceProvider.GetRequiredService<ISystemAccountNameService>();
        BlockingRunner.Run(() => systemAccountNames.ApplyAsync());

        // Configure money formatting for the organisation's currency (spec 028, FR-003), mirroring
        // the culture application above — set once here, before the BlazorWebView renders. Any
        // failure leaves MoneyFormatter on its AUD default and startup continues.
        try
        {
            var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            var settings = BlockingRunner.Run(() => settingsService.GetAsync());
            MoneyFormatter.Configure(CurrencyCatalog.Get(settings?.CurrencyCode ?? "AUD"));
            Log.Information("Money formatting configured for {Currency}", settings?.CurrencyCode ?? "AUD");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to configure money formatting; continuing with the default currency (AUD)");
        }

        // Run plugin migrations
        var migrationRunner = scope.ServiceProvider.GetRequiredService<PluginMigrationRunner>();
        BlockingRunner.Run(() => migrationRunner.RunAsync());

        // Audit trail startup purge (FR-022): startup always continues, but a failure is now both
        // logged AND surfaced into the startup-diagnostic state as a non-fatal warning so it is
        // never silently discarded (spec 028, US8 / FR-025). Resolved via the registered interface
        // — resolving the concrete AuditTrailService type here previously returned null (it was
        // never registered by concrete type), silently skipping the purge while still logging a
        // false "complete" message.
        try
        {
            var auditService = scope.ServiceProvider.GetRequiredService<IAuditTrailService>();
            var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            var settings = BlockingRunner.Run(() => settingsService.GetAsync());
            var retentionYears = settings?.AuditRetentionYears ?? 5;

            BlockingRunner.Run(() => auditService.PurgeOlderThanAsync(DateTime.UtcNow.AddYears(-retentionYears)));
            Log.Information("Audit trail startup purge complete (retention: {RetentionYears} year(s))", retentionYears);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Audit trail purge failed during startup; startup continues");
            diagnosticService.RecordWarning("The startup cleanup of expired audit-trail entries did not complete. Your records are intact; it will be retried the next time the app starts.");
        }
    }
}
