using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Contracting.Domain.Entities.master;
using Contracting.Shared.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Contracting.IntegrationTests;

/// <summary>
/// One branch, five departments. The people the tests are about hold different roles in them:
/// <list type="bullet">
/// <item><c>Mixed</c>: Team Lead of Alpha, Site engineer in Beta (which has its own lead) and in Gamma (which has none).</item>
/// <item><c>MixedOffice</c>: Team Lead of Delta, Office engineer in Beta.</item>
/// </list>
/// </summary>
public class World : IAsyncLifetime
{
    public const string Password = "Test@12345";
    public TestApp App { get; } = new();

    public Guid Alpha, Beta, Gamma, Delta, Epsilon, Project;
    public Dictionary<string, Guid> Roles = new();
    public Dictionary<string, Guid> Statuses = new();
    public User Admin = null!, Mixed = null!, MixedOffice = null!, BetaLead = null!, BetaSite = null!, BetaOffice = null!,
        AlphaSite = null!, AlphaOffice = null!, GammaOffice = null!, Outsider = null!;

    public async Task InitializeAsync()
    {
        await App.CreateDatabaseAsync();
        _ = App.Server;

        await App.WithDb(async db =>
        {
            foreach (var (code, kind, order) in new[]
                     {
                         (MasterStatusCodes.New, StatusKinds.New, 1), (MasterStatusCodes.InProgress, StatusKinds.InProgress, 2),
                         (MasterStatusCodes.Completed, StatusKinds.Completed, 3), (MasterStatusCodes.Rejected, StatusKinds.Rejected, 4),
                         (MasterStatusCodes.MissingInformation, StatusKinds.PendingInfo, 5), (MasterStatusCodes.Hold, StatusKinds.OnHold, 6)
                     })
                if (!await db.Statuses.AnyAsync(s => s.Code == code))
                    db.Statuses.Add(new Status { nameEn = code, nameAr = code, Code = code, Kind = kind, orderNumber = order, showInDropdown = true });

            var branch = new Branch { nameEn = "Test branch", nameAr = "Test branch", currency = "EGP" };
            db.Branches.Add(branch);
            var departments = new[] { "Alpha", "Beta", "Gamma", "Delta", "Epsilon" }
                .Select(n => new Department { nameEn = n, nameAr = n, Branch = branch }).ToArray();
            db.Departmentes.AddRange(departments);
            var project = new Project { nameEn = "Test project", nameAr = "Test project", Branch = branch };
            db.Projects.Add(project);
            await db.SaveChangesAsync();

            (Alpha, Beta, Gamma, Delta, Epsilon) = (departments[0].Id, departments[1].Id, departments[2].Id, departments[3].Id, departments[4].Id);
            Project = project.Id;
            Roles = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id);
            Statuses = (await db.Statuses.Where(s => s.Code != null).ToListAsync()).GroupBy(s => s.Code!).ToDictionary(g => g.Key, g => g.First().Id);
            return 0;
        });

        Admin = await SignIn("superadmin@shop.com", "SuperAdmin@123");
        AllowMixedRoles(true);

        BetaLead = await Create("betalead", (Beta, Lead));
        BetaSite = await Create("betasite", (Beta, Site));
        BetaOffice = await Create("betaoffice", (Beta, Office));
        AlphaSite = await Create("alphasite", (Alpha, Site));
        AlphaOffice = await Create("alphaoffice", (Alpha, Office));
        GammaOffice = await Create("gammaoffice", (Gamma, Office));
        Outsider = await Create("outsider", (Epsilon, Site));
        Mixed = await Create("mixed", (Beta, Site), (Alpha, Lead), (Gamma, Site));
        MixedOffice = await Create("mixedoffice", (Beta, Office), (Delta, Lead));
    }

    public async Task DisposeAsync() => await App.DisposeAsync();

    public const string Lead = RoleNames.Teamleadengineer, Site = RoleNames.Siteengineer, Office = RoleNames.Officeengineer;

    public void AllowMixedRoles(bool allowed) =>
        App.Services.GetRequiredService<IConfiguration>()["AppSettings:AllowMixedDepartmentRoles"] = allowed.ToString();

    // ── People ────────────────────────────────────────────────────────────

    public Task<HttpResponseMessage> TryCreate(string name, IEnumerable<string>? globalRoles, params (Guid Department, string Role)[] departments) =>
        Admin.Http.PostAsJsonAsync("api/Engineer", new
        {
            nameEn = name, nameAr = name, email = $"{name}@tests.local", password = Password,
            phoneNumber = "01000000000", departmentId = departments[0].Department,
            roles = (globalRoles ?? departments.Select(d => d.Role).Distinct()).Select(r => Roles[r]),
            departmentRoles = departments.Select(d => new { departmentId = d.Department, roleId = Roles[d.Role] })
        });

    public async Task<User> Create(string name, params (Guid Department, string Role)[] departments)
    {
        var response = await TryCreate(name, null, departments);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await SignIn($"{name}@tests.local", Password);
    }

    public Task<HttpResponseMessage> TryUpdate(User user, Guid? activeDepartment, params (Guid Department, string Role)[] departments) =>
        Admin.Http.PutAsJsonAsync("api/Engineer", new
        {
            id = user.EngineerId, applicationUserId = user.UserId, nameEn = user.Name, nameAr = user.Name, email = user.Name,
            phoneNumber = "01000000001", changeDepartmentId = activeDepartment,
            roles = departments.Select(d => d.Role).Distinct().Select(r => Roles[r]),
            departmentRoles = departments.Select(d => new { departmentId = d.Department, roleId = Roles[d.Role] })
        });

    public async Task<User> SignIn(string email, string password = Password)
    {
        var response = await App.CreateClient().PostAsJsonAsync("api/Auth/login", new { userNameOrEmail = email, password });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return UserFrom(email, await response.Json());
    }

    public async Task<User> Switch(User user, Guid department)
    {
        var response = await user.Http.PostAsync($"api/Auth/switch-department/{department}", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return UserFrom(user.Name, await response.Json());
    }

    public async Task<User> Refresh(User user)
    {
        var response = await App.CreateClient().PostAsJsonAsync("api/Auth/refresh", new { refreshToken = user.RefreshToken });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return UserFrom(user.Name, await response.Json());
    }

    private User UserFrom(string name, JsonElement pair)
    {
        var access = pair.GetProperty("accessToken").GetString()!;
        var token = new JwtSecurityTokenHandler().ReadJwtToken(access);
        var http = App.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return new User(name, http, token, pair.GetProperty("refreshToken").GetString()!);
    }

    // ── Requests ──────────────────────────────────────────────────────────

    public async Task<Guid> Raise(User by, string kind, Guid department, Guid? assignTo = null)
    {
        var response = await TryRaise(by, kind, department, assignTo);
        Assert.True(response.IsSuccessStatusCode, $"{kind}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Json()).GetProperty("id").GetGuid();
    }

    public Task<HttpResponseMessage> TryRaise(User by, string kind, Guid department, Guid? assignTo = null)
    {
        var form = new MultipartFormDataContent { { new StringContent(department.ToString()), "DepartmentId" } };
        void Add(string key, string value) => form.Add(new StringContent(value), key);

        switch (kind)
        {
            case EngineerKind:
                Add("ProjectId", Project.ToString()); Add("RequestTitle", "t"); Add("Descreption", "d");
                return by.Http.PostAsync("api/EngineerRequest", form);
            case InternalKind:
                Add("RequestTitle", "t"); Add("Descreption", "d");
                if (assignTo.HasValue) Add("AssignToEngineerId", assignTo.Value.ToString());
                return by.Http.PostAsync("api/EngineerRequest/internal", form);
            case LaborKind:
                Add("ProjectId", Project.ToString()); Add("AttendanceDate", "2026-01-01"); Add("SiteName", "s");
                Add("Records[0].Name", "worker"); Add("Records[0].DailyRate", "100"); Add("Records[0].AttendanceStatus", "Present");
                return by.Http.PostAsync("api/LaborAttendance", form);
            case FinancialKind:
                Add("ProjectId", Project.ToString()); Add("EmployeeName", "e"); Add("RequestDate", "2026-01-01");
                Add("FromDate", "2026-01-01"); Add("ToDate", "2026-01-02"); Add("AdvanceAmount", "100");
                Add("Items[0].ItemName", "i"); Add("Items[0].Value", "10");
                return by.Http.PostAsync("api/FinancialClearance", form);
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind);
        }
    }

    public const string EngineerKind = "EngineerRequest", InternalKind = "InternalRequest", LaborKind = "LaborAttendance", FinancialKind = "FinancialClearance";

    public static string Route(string kind) => kind == InternalKind ? EngineerKind : kind;

    public async Task<HttpStatusCode> Open(User user, string kind, Guid id) =>
        (await user.Http.GetAsync($"api/{Route(kind)}/{id}")).StatusCode;

    public Task<HttpResponseMessage> Reassign(User by, string kind, Guid id, Guid to) =>
        by.Http.PostAsJsonAsync($"api/{Route(kind)}/{id}/reassign", new { assignToId = to, assignedToId = to });

    public Task<HttpResponseMessage> AssignToMe(User by, string kind, Guid id) =>
        by.Http.PostAsync($"api/EngineerRequest/{id}/assign-to-me?requestType={kind}", null);

    /// <summary>Assignment through the action endpoint, which is what the "assign" form uses.</summary>
    public Task<HttpResponseMessage> AssignByAction(User by, string kind, Guid id, Guid to)
    {
        if (kind == LaborKind)
            return by.Http.PostAsJsonAsync($"api/LaborAttendance/{id}/action", new { actionType = "Assign", assignedToId = to });

        var form = new MultipartFormDataContent();
        if (kind == FinancialKind)
        {
            form.Add(new StringContent("Assign"), "ActionType");
            form.Add(new StringContent(to.ToString()), "AssignedToId");
        }
        else
        {
            form.Add(new StringContent(to.ToString()), "assignToId");
            form.Add(new StringContent("2"), "timeDuration");
            form.Add(new StringContent("2027-01-10"), "startDate");
        }
        return by.Http.PostAsync($"api/{Route(kind)}/{id}/action", form);
    }

    public async Task<Guid?> AssigneeOf(string kind, Guid id) => await App.WithDb(async db => kind switch
    {
        LaborKind => (await db.LaborAttendanceRequests.AsNoTracking().FirstAsync(r => r.Id == id)).AssignedToId,
        FinancialKind => (await db.FinancialClearances.AsNoTracking().FirstAsync(r => r.Id == id)).AssignedToId,
        _ => (await db.EngineerRequests.AsNoTracking().FirstAsync(r => r.Id == id)).assignToId
    });

    public async Task<Dictionary<Guid, JsonElement>> Feed(User user, string query = "") =>
        (await Rows(user, $"api/EngineerRequest/appliedOrCreatedReqeust?{query}")).ToDictionary(r => r.GetProperty("id").GetGuid());

    public async Task<HashSet<Guid>> List(User user, string path) =>
        (await Rows(user, path + "?")).Select(r => r.GetProperty("id").GetGuid()).ToHashSet();

    private static async Task<List<JsonElement>> Rows(User user, string url)
    {
        var rows = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var response = await user.Http.GetAsync($"{url}&PageIndex={page}&PageSize=100");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var items = (await response.Json()).GetProperty("items").EnumerateArray().ToList();
            rows.AddRange(items);
            if (items.Count < 100) return rows;
        }
    }
}

public record User(string Name, HttpClient Http, JwtSecurityToken Token, string RefreshToken)
{
    public Guid EngineerId => Guid.Parse(Token.Claims.First(c => c.Type == "engineerId").Value);
    public Guid UserId => Guid.Parse((Token.Claims.FirstOrDefault(c => c.Type == "sub") ?? Token.Claims.First(c => c.Type == System.Security.Claims.ClaimTypes.NameIdentifier)).Value);
    public Guid ActiveDepartment => Guid.Parse(Claim("departmentId")!);
    public string? Claim(string type) => Token.Claims.FirstOrDefault(c => c.Type == type)?.Value;
    public HashSet<string> TokenRoles => Token.Claims
        .Where(c => c.Type is "role" or System.Security.Claims.ClaimTypes.Role).Select(c => c.Value).ToHashSet();
}

public static class HttpExtensions
{
    public static async Task<JsonElement> Json(this HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
