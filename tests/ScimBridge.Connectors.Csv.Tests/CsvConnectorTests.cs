using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ScimBridge.Connectors.Csv.Tests;

public sealed class CsvConnectorTests : IDisposable
{
    private const string Header = "employeeId,active,givenName,familyName,displayName,title,department,managerId,workEmail,workPhone,hireDate,leaveDate";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"scimbridge-{Guid.NewGuid():N}.csv");

    public void Dispose() => File.Delete(_path);

    private async Task<List<ScimUser>> Import(string content, string delimiter = ",", Encoding? encoding = null)
    {
        await File.WriteAllTextAsync(_path, content, encoding ?? new UTF8Encoding(false), TestContext.Current.CancellationToken);
        return await Read(delimiter);
    }

    private async Task<List<ScimUser>> Read(string delimiter = ",", ScimRequestContext? context = null)
    {
        var connector = new CsvConnector(Options.Create(new CsvOptions { Path = _path, Delimiter = delimiter }));
        var users = new List<ScimUser>();
        await foreach (var user in connector.ImportUsersAsync(context ?? ScimRequestContext.None)) users.Add(user);
        return users;
    }

    [Fact]
    public async Task ReadsEveryColumn()
    {
        var user = Assert.Single(await Import(
            $"{Header}\nE1,true,Zoë,\"de Vries, MSc\",Zoë de Vries,Engineer,R&D,E9,zoe@example.com,+31 20 123,2026-01-15,2026-12-31T17:00:00+01:00\n"));

        Assert.Equal("E1", user.Id);
        Assert.True(user.Active);
        Assert.Equal(("Zoë", "de Vries, MSc"), (user.Name!.GivenName, user.Name.FamilyName));
        Assert.Equal(("Zoë de Vries", "Engineer"), (user.DisplayName, user.Title));
        Assert.Equal(("zoe@example.com", "work"), (user.Emails!.Single().Value, user.Emails!.Single().Type));
        Assert.Equal(("+31 20 123", "work"), (user.PhoneNumbers!.Single().Value, user.PhoneNumbers!.Single().Type));
        var enterprise = user.AdditionalAttributes![ScimSchemas.EnterpriseUser];
        Assert.Equal("R&D", enterprise.GetProperty("department").GetString());
        Assert.Equal("E9", enterprise.GetProperty("manager").GetProperty("value").GetString());
        var dates = user.AdditionalAttributes[CsvConnector.ExtensionSchema];
        Assert.Equal("2026-01-15T00:00:00+00:00", dates.GetProperty("hireDate").GetString());
        Assert.Equal("2026-12-31T17:00:00+01:00", dates.GetProperty("leaveDate").GetString());
    }

    [Fact]
    public async Task OptionalColumnsMayBeMissingAndEmptyValuesAreLeftOut()
    {
        var user = Assert.Single(await Import("EmployeeID;Active;GivenName;FamilyName;Title\nE1;FALSE;Jan;Jansen;\n", ";"));

        Assert.False(user.Active);
        Assert.Equal("Jan Jansen", user.DisplayName);
        Assert.Null(user.Title);
        Assert.Null(user.Emails);
        Assert.Null(user.AdditionalAttributes);
        Assert.Equal("", user.UserName);
    }

    [Fact]
    public async Task SkipsRowsItCannotTrust()
    {
        var users = await Import(
            "employeeId,active,givenName,familyName\n" +
            ",true,No,Id\n" +
            "E2,,Empty,Active\n" +
            "E3,yes,Unknown,Active\n" +
            "E4,true,Good,Row\n" +
            "E6,true,\"Bad\"quote,Row\n" +
            "E5,true,Cut");
        Assert.Equal("E4", Assert.Single(users).Id);
    }

    [Fact]
    public async Task ReportsHowManyRowsItSkipped()
    {
        var log = new ListLogger();
        var context = new ScimRequestContext("test", log, TestContext.Current.CancellationToken);
        const string header = "employeeId,active,givenName,familyName\n";

        await File.WriteAllTextAsync(_path, header + ",true,No,Id\nE2,yes,Unknown,Active\nE3,true,Good,Row\nE4,true,Cut", TestContext.Current.CancellationToken);
        Assert.Single(await Read(context: context));
        Assert.StartsWith("Skipped 3 rows", log.Messages.Last());

        log.Messages.Clear();
        await File.WriteAllTextAsync(_path, header + "E3,true,Good,Row\n", TestContext.Current.CancellationToken);
        Assert.Single(await Read(context: context));
        Assert.Empty(log.Messages);
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    [Fact]
    public async Task LeavesOutADateItCannotRead()
    {
        var user = Assert.Single(await Import("employeeId,active,givenName,familyName,hireDate\nE1,true,A,B,15-01-2026\n"));
        Assert.Null(user.AdditionalAttributes);
    }

    [Fact]
    public async Task ReadsTheFileAgainOnEveryRun()
    {
        const string content = "employeeId,active,givenName,familyName\nE1,true,A,B\n";
        Assert.Single(await Import(content));
        Assert.Single(await Read());
        Assert.Equal(content, await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FailsOnAMissingColumnFileOrHeader()
    {
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => Import("employeeId;active;givenName;familyName\nE1;true;A;B\n"));
        Assert.Contains("Csv__Delimiter", ex.Message);
        await Assert.ThrowsAsync<InvalidDataException>(() => Import(""));
        File.Delete(_path);
        await Assert.ThrowsAsync<FileNotFoundException>(() => Read());
    }

    [Fact]
    public async Task FailsOnAFileThatIsNotUtf8()
    {
        await Assert.ThrowsAsync<DecoderFallbackException>(() =>
            Import("employeeId,active,givenName,familyName\nE1,true,Zoë,B\n", encoding: Encoding.Latin1));
    }
}
