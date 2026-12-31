# SCIM Bridge CSV connector

Imports users from one CSV file into Entra, for example an HR export on a file share. On every run it reads the whole file again, changed or not. Entra finds nothing to update for users that stayed the same.

It only imports: it serves no SCIM endpoints and never writes to, moves or remembers the file. How the import itself works, and what to set up in Entra, is in [Importing users into Entra](https://github.com/iamrobbert/SCIM-Bridge/blob/main/docs/inbound-provisioning.md) in the [SCIM Bridge](https://github.com/iamrobbert/SCIM-Bridge) repository.

## Settings

| Variable | Default | |
|---|---|---|
| `Csv__Path` | | Required. The file to import, for example `/data/users.csv`. Mount the share into the container; read-only is enough. |
| `Csv__Delimiter` | `,` | Use `;` for exports from an Excel with Dutch regional settings. |

## The file

- UTF-8 with a header row. A file in another encoding fails the run, so names never arrive mangled.
- Column names are not case-sensitive, and their order does not matter. Extra columns are ignored.
- Put quotes around values that contain the delimiter.
- Every row is a complete user, also when the file holds only the users that changed.
- Leavers stay in the file with `active` set to `false`. Users that are not in the file are left alone.

If the file holds only changes, it must stay in place until a run has read it. Run the import more often than the export, or export everyone.

A file that is read while it is being written can end in a cut-off value. The next run corrects that, but it is better to write to another name and rename the file when it is done.

## Columns

| Column | Required | SCIM attribute | Notes |
|---|---|---|---|
| `employeeId` | Yes | `externalId` | Entra matches on it, by default against `employeeId`. A row without it is skipped. |
| `active` | Yes | `active` | `true` or `false`. A row with anything else is skipped, so a bad export enables or disables nobody. |
| `givenName` | Yes | `name.givenName` | |
| `familyName` | Yes | `name.familyName` | |
| `displayName` | No | `displayName` | Built from the two names when empty. |
| `title` | No | `title` | |
| `department` | No | `urn:ietf:params:scim:schemas:extension:enterprise:2.0:User:department` | |
| `managerId` | No | `urn:ietf:params:scim:schemas:extension:enterprise:2.0:User:manager` | The manager's `employeeId`. |
| `workEmail` | No | `emails[type eq "work"].value` | |
| `workPhone` | No | `phoneNumbers[type eq "work"].value` | |
| `hireDate` | No | `urn:ietf:params:scim:schemas:extension:scimbridge:1.0:User:hireDate` | `2026-12-31` or `2026-12-31T17:00:00+01:00`. A date without a time zone is UTC. Add the attribute in Entra and map it to `employeeHireDate`. |
| `leaveDate` | No | `urn:ietf:params:scim:schemas:extension:scimbridge:1.0:User:leaveDate` | As above, for `employeeLeaveDateTime`. |

A missing required column, or a missing file, fails the run. A skipped row is logged with its row number (the first row after the header is 1), and the number of skipped rows is logged at the end of the file. The `skipped` in the bridge's own last line does not include them.

The file has no login name, so in Entra map `userPrincipalName` and `mailNickname` yourself; see step 3 of [Set up Entra](https://github.com/iamrobbert/SCIM-Bridge/blob/main/docs/inbound-provisioning.md#set-up-entra).

The column names are fixed for now. They are meant to become configurable, because not every HR export can be changed; they live in `src/ScimBridge.Connectors.Csv/CsvColumns.cs` for that reason.

## Try it

This imports the sample file, `deploy/csv/users.csv`, as a dry run: it reads and checks the users and sends nothing.

```bash
docker compose -f deploy/docker-compose.yml run --rm --build scim-bridge-csv import
```

To send users to Entra, set the endpoint and credentials in `deploy/docker-compose.yml`. All `Inbound__*` settings are in the [configuration reference](https://github.com/iamrobbert/SCIM-Bridge/blob/main/docs/configuration.md#import-into-entra).

## Develop

```bash
dotnet test
docker build -f hosts/ScimBridge.Host.Csv/Dockerfile -t scim-bridge-csv .
```

| Path | What it is |
|---|---|
| `src/ScimBridge.Connectors.Csv` | The connector. |
| `hosts/ScimBridge.Host.Csv` | The container: Program.cs and Dockerfile. |
| `tests/ScimBridge.Connectors.Csv.Tests` | Tests for reading the file, and the SCIM Bridge import conformance tests on the sample file. |

## Packages

The SCIM Bridge packages come from nuget.org. Their version is `ScimBridgeVersion` in `Directory.Build.props`, and Dependabot opens a pull request when there is a new one.

## Commit messages

Use [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/), such as `fix: handle an empty name`. CI checks the title of a pull request, which becomes the commit on `main`.

## License

[MIT](LICENSE)
