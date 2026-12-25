using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Clients)]
public class CustomerServiceController : global::RadaTik.Controllers.CustomerServiceController
{
    public CustomerServiceController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IPermissionService permissionService,
        ICustomerServiceAssistantService assistant,
        ICustomerServiceOpsService ops,
        ICustomerServiceAiTeamService aiTeam,
        ICustomerServiceAiEmployeeService aiEmployee,
        ICustomerServiceSocialPostService socialPosts,
        ICustomerServiceAiTechnicalReportService technicalReports,
        ICustomerServiceAiStudyReportService studyReports,
        ICustomerServiceMikroTikScriptService mikroTikScripts,
        ICustomerServiceAiWorkforceService workforce,
        ICustomerServiceAiReportService aiReport,
        ICustomerServiceAiDeskService aiDesk,
        ICustomerServiceAiCurriculumTrainingService curriculumTraining,
        ICustomerServiceSettingsSaveService settingsSave)
        : base(db, userManager, permissionService, assistant, ops, aiTeam, aiEmployee, socialPosts, technicalReports, studyReports, mikroTikScripts, workforce, aiReport, aiDesk, curriculumTraining, settingsSave)
    {
    }
}
