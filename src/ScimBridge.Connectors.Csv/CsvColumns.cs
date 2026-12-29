namespace ScimBridge.Connectors.Csv;

/// <summary>
/// The column names the connector reads, in one place. They are fixed for now; because not every HR export can be
/// changed, they are meant to become configurable, which then only takes binding this class to configuration.
/// </summary>
internal sealed class CsvColumns
{
    public string EmployeeId { get; init; } = "employeeId";
    public string Active { get; init; } = "active";
    public string GivenName { get; init; } = "givenName";
    public string FamilyName { get; init; } = "familyName";
    public string DisplayName { get; init; } = "displayName";
    public string Title { get; init; } = "title";
    public string Department { get; init; } = "department";
    public string ManagerId { get; init; } = "managerId";
    public string WorkEmail { get; init; } = "workEmail";
    public string WorkPhone { get; init; } = "workPhone";
    public string HireDate { get; init; } = "hireDate";
    public string LeaveDate { get; init; } = "leaveDate";

    public IEnumerable<string> Required => [EmployeeId, Active, GivenName, FamilyName];
}
