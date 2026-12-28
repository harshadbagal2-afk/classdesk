using ClassDesk.Domain.Common;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Platform;

public class Tenant : SoftDeletableEntity
{
    public string Code { get; set; } = string.Empty; // e.g. CLASSDESK, BRIGHT
    public string Name { get; set; } = string.Empty;
    public InstituteType InstituteType { get; set; } = InstituteType.School;
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Address { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string PlanName { get; set; } = "Standard"; // Trial | Standard | Pro | Enterprise
    public int MaxStudents { get; set; } = 500;
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }

    /// <summary>
    /// Features the platform owner switched on or off for this institute, as JSON (<c>{"FEES":false}</c>).
    /// Features not listed use their default — see <see cref="InstituteModules"/>.
    /// </summary>
    public string? ModuleSettings { get; set; }
}
