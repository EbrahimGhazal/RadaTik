namespace RadaTik.ViewModels.Admin;

/// <summary>
/// صف واحد في واجهة صلاحيات الموظف: خدمة مفعّلة + خلايا CRUD + قدرات خاصة.
/// </summary>
public class EmployeeServicePermissionUiRow
{
    public string FeatureKey { get; set; } = "";

    /// <summary>مجموعة الصفحات في المصفوفة، مثل الشبكة أو المالية.</summary>
    public string Group { get; set; } = "";

    /// <summary>عنوان الخدمة بالعربية.</summary>
    public string Title { get; set; } = "";

    /// <summary>أيقونة Font Awesome بدون البادئة (مثال: users).</summary>
    public string Icon { get; set; } = "puzzle-piece";

    /// <summary>
    /// page = صف خدمة كامل (عرض/إضافة/تعديل/حذف).
    /// feature-toggle = ميزة داخل صفحة: إظهار/إخفاء فقط.
    /// </summary>
    public string Presentation { get; set; } = "page";

    /// <summary>خلايا CRUD الأربع بالترتيب: عرض، إضافة، تعديل، حذف.</summary>
    public List<EmployeeServicePermissionUiCrudCell> CrudCells { get; set; } = [];

    /// <summary>قدرات خاصة تتجاوز CRUD (استيراد، جرد، اعتماد…).</summary>
    public List<EmployeeServicePermissionUiSlot> SpecialSlots { get; set; } = [];

    /// <summary>توافق مؤقت مع القوالب التي ما زالت تكرار <c>Slots</c>.</summary>
    public IEnumerable<EmployeeServicePermissionUiSlot> Slots =>
        SpecialSlots.Count > 0
            ? SpecialSlots
            : CrudCells.Select(c => new EmployeeServicePermissionUiSlot
            {
                Label = c.Label,
                PermissionIds = c.PermissionIds,
                Hint = c.Hint
            });

    public bool IsFeatureToggle =>
        string.Equals(Presentation, "feature-toggle", StringComparison.OrdinalIgnoreCase);
}

/// <summary>خلية CRUD واحدة (عرض/إضافة/تعديل/حذف).</summary>
public class EmployeeServicePermissionUiCrudCell
{
    public EmployeePermissionCrudAction Action { get; set; }

    public string Label { get; set; } = "";

    /// <summary>معرّفات الصلاحيات؛ فارغ = غير متاح لهذه الخدمة.</summary>
    public List<int> PermissionIds { get; set; } = [];

    public bool IsAvailable => PermissionIds.Count > 0;

    public string? Hint { get; set; }
}

/// <summary>خانة قدرة خاصة وقد ترتبط بعدة مفاتيح صلاحية.</summary>
public class EmployeeServicePermissionUiSlot
{
    public string Label { get; set; } = "";

    /// <summary>معرّفات الصلاحيات في جدول Permissions لهذه الخانة (فارغ = غير متاح بعد).</summary>
    public List<int> PermissionIds { get; set; } = [];

    public string? Hint { get; set; }
}

public enum EmployeePermissionCrudAction
{
    View = 0,
    Create = 1,
    Edit = 2,
    Delete = 3
}
