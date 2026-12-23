using Campusza.AwsS3;
using Campusza.Utils;

namespace Campusza
{
    public static class ServicesConfiguration
    {
        public static void AddCustomServices(this IServiceCollection services)
        {
            services.AddSingleton<IQueryBuilderProvider, QueryBuilderProvider>();
            services.AddSingleton<Campusza.Services.Campusza.CampuszaCache>();
            services.AddTransient<CustomCryptography>();
            services.AddSingleton<AwsS3Service>();

            services.AddScoped<Campusza.Services.Campusza.EmailService>();
            services.AddScoped<Campusza.Services.Campusza.IEmailSender>(sp =>
                sp.GetRequiredService<Campusza.Services.Campusza.EmailService>());
            services.AddScoped<Campusza.Services.Campusza.AuthenticationService>();
            services.AddScoped<Campusza.Services.Campusza.StudentService>();
            services.AddScoped<Campusza.Services.Campusza.StaffService>();
            services.AddScoped<Campusza.Services.Campusza.ClassService>();
            services.AddScoped<Campusza.Services.Campusza.TermService>();
            services.AddScoped<Campusza.Services.Campusza.CollegeService>();
            services.AddScoped<Campusza.Services.Campusza.ClassConfigurationService>();
            services.AddScoped<Campusza.Services.Campusza.AttendanceService>();
            services.AddScoped<Campusza.Services.Campusza.YearExportService>();
            services.AddScoped<Campusza.Services.Campusza.RosterImportService>();
            services.AddScoped<Campusza.Services.Campusza.DashboardService>();
            services.AddScoped<Campusza.Services.Campusza.DashboardInsightService>();
            services.AddScoped<Campusza.Services.Campusza.OrganizationService>();
            services.AddScoped<Campusza.Services.Campusza.OrganizationRegistrationService>();
            services.AddScoped<Campusza.Services.Campusza.UserService>();
            services.AddScoped<Campusza.Services.Campusza.UserLoginService>();
            services.AddScoped<Campusza.Services.Campusza.StudentUserService>();
            services.AddScoped<Campusza.Services.Campusza.ReferenceValueService>();
            services.AddScoped<Campusza.Services.Campusza.StaffScheduleService>();
            services.AddScoped<Campusza.Services.Campusza.GradePeriodService>();
            services.AddScoped<Campusza.Services.Campusza.StaffLeaveService>();
            services.AddScoped<Campusza.Services.Campusza.StaffReplacementService>();
            services.AddScoped<Campusza.Services.Campusza.StudentGradeService>();
            services.AddScoped<Campusza.Services.Campusza.DocumentRequirementStudentService>();
            services.AddScoped<Campusza.Services.Campusza.StudentPromotionService>();
            services.AddScoped<Campusza.Services.Campusza.StudentEnrollmentService>();
            services.AddScoped<Campusza.Services.Campusza.StudentFeeService>();
            services.AddScoped<Campusza.Services.Campusza.FeeBillingService>();
            services.AddSingleton<Campusza.Services.Campusza.ISchoolMessageProvider, Campusza.Services.Campusza.NoOpSchoolMessageProvider>();
            services.AddScoped<Campusza.Services.Campusza.OrganizationIdResolver>();
            services.AddScoped<Campusza.Services.Campusza.AdmissionNumberService>();
            services.AddScoped<Campusza.Services.Campusza.PageService>();
            services.AddScoped<Campusza.Services.Campusza.HomeworkService>();
            services.AddScoped<Campusza.Services.Campusza.SchoolCalendarService>();
            services.AddScoped<Campusza.Services.Campusza.SchoolNoticeService>();
            services.AddScoped<Campusza.Services.Campusza.OrganizationAssetService>();

            services.AddScoped<Campusza.Services.Campusza.ExamAuditService>();
            services.AddScoped<Campusza.Services.Campusza.ExamOrganizationTimeService>();
            services.AddScoped<Campusza.Services.Campusza.ExamSubjectEligibilityService>();
            services.AddScoped<Campusza.Services.Campusza.ExamValidationService>();
            services.AddScoped<Campusza.Services.Campusza.ExamSeriesService>();
            services.AddScoped<Campusza.Services.Campusza.ExamSessionService>();
            services.AddScoped<Campusza.Services.Campusza.ExamRoomService>();
            services.AddScoped<Campusza.Services.Campusza.ExamMarkService>();
            services.AddScoped<Campusza.Services.Campusza.ExamSessionRoomService>();
            services.AddScoped<Campusza.Services.Campusza.ExamSeatingService>();
            services.AddScoped<Campusza.Services.Campusza.ExamInvigilatorService>();

            services.AddScoped<Campusza.Services.Campusza.ParentAccessGuard>();
            services.AddScoped<Campusza.Services.Campusza.ParentAuthService>();
            services.AddScoped<Campusza.Services.Campusza.ParentStudentLinkService>();
            services.AddScoped<Campusza.Services.Campusza.ParentPageService>();
            services.AddScoped<Campusza.Services.Campusza.StudentPageService>();
        }
    }
}
