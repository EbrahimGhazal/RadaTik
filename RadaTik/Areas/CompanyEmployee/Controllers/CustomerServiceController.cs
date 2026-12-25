using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;

namespace RadaTik.Areas.CompanyEmployee.Controllers;

[Area("CompanyEmployee")]
[Authorize(Roles = $"{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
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

    /// <summary>
    /// موظف الشركة: صلاحية الصفحة تُفرَض عبر EmployeeGrantedPageFilter وفق مصفوفة الصلاحيات.
    /// </summary>
    protected override Task<bool> CanUseAsync() => Task.FromResult(true);

    /// <summary>
    /// موظف الشركة: إعدادات/وكلاء/تنظيم AI تُفرَض عبر EmployeeGrantedPageFilter.
    /// </summary>
    protected override Task<bool> CanManageSettingsAsync() => Task.FromResult(true);
}
