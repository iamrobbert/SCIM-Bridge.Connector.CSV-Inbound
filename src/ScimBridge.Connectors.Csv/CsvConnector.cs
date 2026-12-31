using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.VisualBasic.FileIO;

namespace ScimBridge.Connectors.Csv;

/// <summary>
/// Imports users from one CSV file, for example an HR export on a mounted file share. Every run reads the whole
/// file again, changed or not; Entra finds nothing to update for users that stayed the same. The connector never
/// writes to, moves or remembers the file. See the README for the columns and what they become in SCIM.
/// </summary>
public sealed class CsvConnector(IOptions<CsvOptions> options) : IUserImporter
{
    /// <summary>The extension that carries hireDate and leaveDate, which the standard SCIM schemas do not have.</summary>
    public const string ExtensionSchema = "urn:ietf:params:scim:schemas:extension:scimbridge:1.0:User";

    private static readonly CsvColumns Columns = new();

    // Throws on bytes that are not UTF-8, so a file in another encoding fails instead of putting mangled names in Entra.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async IAsyncEnumerable<ScimUser> ImportUsersAsync(ScimRequestContext context)
    {
        var settings = options.Value;
        var log = context.Logger;

        // The most permissive sharing, so reading never gets in the way of the system that writes the file.
        await using var file = new FileStream(settings.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file, StrictUtf8);
        // Part of .NET: handles quotes, delimiters inside quotes, and blank lines.
        using var csv = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        csv.SetDelimiters(settings.Delimiter);

        var header = csv.ReadFields()
            ?? throw new InvalidDataException($"{settings.Path} is empty; expected a header row.");
        int IndexOf(string column) => Array.FindIndex(header, h => h.Equals(column, StringComparison.OrdinalIgnoreCase));
        var missing = Columns.Required.Where(c => IndexOf(c) < 0).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidDataException(
                $"{settings.Path} has no column {string.Join(", ", missing)}. Check the header row and Csv__Delimiter ('{settings.Delimiter}').");
        }

        var skipped = 0;
        for (var row = 1; !csv.EndOfData; row++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            string[] fields;
            try
            {
                fields = csv.ReadFields() ?? [];
            }
            catch (MalformedLineException)
            {
                skipped++;
                log.LogWarning("Skipped row {Row}: its quotes do not match", row);
                continue;
            }

            // Also catches most half-written last lines of a file that is still being exported.
            if (fields.Length != header.Length)
            {
                skipped++;
                log.LogWarning("Skipped row {Row}: it has {Count} columns, the header has {Expected}", row, fields.Length, header.Length);
                continue;
            }

            // Optional columns that are not in the file read as empty.
            string? Get(string column) => IndexOf(column) is >= 0 and var i && fields[i].Length > 0 ? fields[i] : null;

            if (Get(Columns.EmployeeId) is not { } id)
            {
                skipped++;
                log.LogWarning("Skipped row {Row}: no {Column}", row, Columns.EmployeeId);
                continue;
            }
            // Never guess: a wrong guess enables a leaver or locks out an employee.
            if (!bool.TryParse(Get(Columns.Active), out var active))
            {
                skipped++;
                log.LogWarning("Skipped employee {Id} in row {Row}: {Column} must be true or false", id, row, Columns.Active);
                continue;
            }

            yield return ToUser(id, active, Get, column => log.LogWarning(
                "Employee {Id} in row {Row}: {Column} is not a date like 2026-12-31, so it is left out", id, row, column));
        }

        // The bridge only counts what the connector returns, so its own totals leave these rows out.
        if (skipped > 0) log.LogWarning("Skipped {Skipped} rows of {Path}; the lines above say why", skipped, settings.Path);
    }

    private static ScimUser ToUser(string id, bool active, Func<string, string?> get, Action<string> badDate)
    {
        var given = get(Columns.GivenName);
        var family = get(Columns.FamilyName);
        var fullName = string.Join(' ', new[] { given, family }.OfType<string>());
        var extensions = new Dictionary<string, JsonElement>();

        var enterprise = new Dictionary<string, object>();
        if (get(Columns.Department) is { } department) enterprise["department"] = department;
        if (get(Columns.ManagerId) is { } manager) enterprise["manager"] = new Dictionary<string, string> { ["value"] = manager };
        if (enterprise.Count > 0) extensions[ScimSchemas.EnterpriseUser] = JsonSerializer.SerializeToElement(enterprise);

        var dates = new Dictionary<string, string>();
        AddDate("hireDate", Columns.HireDate);
        AddDate("leaveDate", Columns.LeaveDate);
        if (dates.Count > 0) extensions[ExtensionSchema] = JsonSerializer.SerializeToElement(dates);

        return new ScimUser
        {
            Id = id,
            Active = active,
            Name = new ScimName { GivenName = given, FamilyName = family },
            DisplayName = get(Columns.DisplayName) ?? (fullName.Length > 0 ? fullName : null),
            Title = get(Columns.Title),
            Emails = Work(get(Columns.WorkEmail)),
            PhoneNumbers = Work(get(Columns.WorkPhone)),
            AdditionalAttributes = extensions.Count > 0 ? extensions : null,
        };

        void AddDate(string attribute, string column)
        {
            if (get(column) is not { } text) return;
            // Without a time zone it is read as UTC.
            if (DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ssK"],
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
            {
                dates[attribute] = date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
            }
            else
            {
                badDate(column);
            }
        }
    }

    // Entra only processes values of type work.
    private static List<ScimMultiValued>? Work(string? value) =>
        value is null ? null : [new ScimMultiValued { Value = value, Type = "work", Primary = true }];
}
