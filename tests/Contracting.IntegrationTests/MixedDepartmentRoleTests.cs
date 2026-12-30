using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Contracting.Domain.Entities.master;
using Contracting.Shared.Constants;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static Contracting.IntegrationTests.World;

namespace Contracting.IntegrationTests;

/// <summary>
/// One account, a different role per department: Team Lead in one, ordinary engineer in another.
/// Everything is visible at once with no department switch, and the lead's powers stop at the
/// border of the department they lead.
/// </summary>
public class MixedDepartmentRoleTests : IClassFixture<World>
{
    private readonly World _w;
    public MixedDepartmentRoleTests(World world) => _w = world;

    public static TheoryData<string> AllKinds => new() { EngineerKind, InternalKind, LaborKind, FinancialKind };

    /// <summary>Somebody who may raise this kind of request.</summary>
    private User Raiser(string kind) => kind == InternalKind ? _w.GammaOffice : _w.Outsider;

    // ── Token ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Token_carries_every_role_after_login_switch_and_refresh()
    {
        var user = await _w.Create("token", (_w.Beta, Site), (_w.Epsilon, Lead));
        var both = new HashSet<string> { Site, Lead };

        Assert.Equal(both, user.TokenRoles);
        Assert.Equal(_w.Epsilon, user.ActiveDepartment);          // login prefers the led department

        foreach (var department in new[] { _w.Beta, _w.Epsilon, _w.Beta })
        {
            user = await _w.Switch(user, department);
            Assert.Equal(both, user.TokenRoles);
            Assert.Equal(department, user.ActiveDepartment);
        }

        var refreshed = await _w.Refresh(user);
        Assert.Equal(both, refreshed.TokenRoles);
        Assert.Equal(_w.Beta, refreshed.ActiveDepartment);
        foreach (var claim in new[] { "departmentHaveTeamLeadOrNot", "currency", "branchId" })
            Assert.Equal(user.Claim(claim), refreshed.Claim(claim));
        Assert.Equal("True", refreshed.Claim("departmentHaveTeamLeadOrNot"));

        await _w.Admin.Http.DeleteAsync($"api/Engineer/{user.EngineerId}");
    }

    [Fact]
    public void Single_role_token_is_unchanged()
    {
        Assert.Equal(new HashSet<string> { Site }, _w.BetaSite.TokenRoles);
        Assert.Equal(new HashSet<string> { Lead }, _w.BetaLead.TokenRoles);
        Assert.Equal(new HashSet<string> { Office }, _w.BetaOffice.TokenRoles);
    }

    [Fact]
    public async Task Login_drops_a_role_no_longer_held_in_any_department()
    {
        var user = await _w.Create("demoted", (_w.Beta, Site), (_w.Epsilon, Lead));
        await _w.App.WithDb(db => db.EngineerDepartments
            .Where(ed => ed.EngineerId == user.EngineerId && ed.DepartmentId == _w.Epsilon).ExecuteDeleteAsync());

        Assert.Equal(new HashSet<string> { Site }, (await _w.SignIn(user.Name)).TokenRoles);
    }

    // ── Creating ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_buttons_follow_the_roles_held_anywhere()
    {
        // Site somewhere + lead somewhere: both kinds.
        await _w.Raise(_w.Mixed, EngineerKind, _w.Beta);
        await _w.Raise(_w.Mixed, EngineerKind, _w.Epsilon);
        await _w.Raise(_w.Mixed, InternalKind, _w.Delta);

        // Office + lead never holds the site role, so no site requests.
        await _w.Raise(_w.MixedOffice, InternalKind, _w.Alpha);
        Assert.False((await _w.TryRaise(_w.MixedOffice, EngineerKind, _w.Beta)).IsSuccessStatusCode);

        // Single-role users are as before.
        Assert.False((await _w.TryRaise(_w.BetaLead, EngineerKind, _w.Beta)).IsSuccessStatusCode);
        Assert.False((await _w.TryRaise(_w.BetaSite, InternalKind, _w.Beta)).IsSuccessStatusCode);
    }

    // ── Seeing ────────────────────────────────────────────────────────────

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Sees_everything_in_the_led_department_and_the_member_rule_elsewhere(string kind)
    {
        var inLed = await _w.Raise(Raiser(kind), kind, _w.Alpha);
        var inMemberWithLead = await _w.Raise(Raiser(kind), kind, _w.Beta);
        var inLeaderless = await _w.Raise(Raiser(kind), kind, _w.Gamma);
        var elsewhere = await _w.Raise(Raiser(kind), kind, _w.Epsilon);

        var assignedInMember = await _w.Raise(Raiser(kind), kind, _w.Beta);
        Assert.True((await _w.Reassign(_w.BetaLead, kind, assignedInMember, _w.Mixed.EngineerId)).IsSuccessStatusCode);

        // The active department must not matter.
        foreach (var active in new[] { _w.Alpha, _w.Beta, _w.Gamma })
        {
            var mixed = await _w.Switch(_w.Mixed, active);
            var feed = await _w.Feed(mixed);

            foreach (var (id, visible) in new[]
                     {
                         (inLed, true), (assignedInMember, true), (inLeaderless, true), (inMemberWithLead, false), (elsewhere, false)
                     })
            {
                Assert.Equal(visible, feed.ContainsKey(id));
                Assert.Equal(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound, await _w.Open(mixed, kind, id));
            }
        }
    }

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Whatever_any_list_shows_can_be_opened(string kind)
    {
        await _w.Raise(Raiser(kind), kind, _w.Gamma);
        await _w.Raise(kind == InternalKind ? _w.AlphaOffice : _w.AlphaSite, kind, _w.Epsilon);   // raised by the led team

        foreach (var user in new[] { _w.Mixed, _w.MixedOffice, _w.BetaLead, _w.BetaSite, _w.BetaOffice, _w.GammaOffice, _w.AlphaSite })
            foreach (var row in (await _w.Feed(user, $"&RequestType={kind}")).Keys)
                Assert.True(await _w.Open(user, kind, row) == HttpStatusCode.OK, $"{user.Name} sees {kind} {row} in the feed but cannot open it");
    }

    [Fact]
    public async Task Counts_match_the_feed()
    {
        foreach (var kind in new[] { EngineerKind, InternalKind, LaborKind, FinancialKind })
            await _w.Raise(Raiser(kind), kind, _w.Gamma);

        foreach (var user in new[] { _w.Mixed, _w.MixedOffice, _w.BetaLead, _w.BetaSite })
        {
            var feed = await _w.Feed(user);
            var counts = await (await user.Http.GetAsync($"api/Engineer/{user.EngineerId}/request-count-by-status")).Json();
            var total = counts.EnumerateArray().Sum(c => c.EnumerateObject()
                .Where(p => p.Value.ValueKind == JsonValueKind.Number && p.Name is "count" or "transferCount" or "laborCount" or "financialCount" or "laborAttendanceCount" or "financialClearanceCount")
                .Sum(p => p.Value.GetInt32()));
            Assert.True(feed.Count == total, $"{user.Name}: feed {feed.Count}, counts {total}: {counts}");
        }
    }

    [Fact]
    public async Task Internal_list_keeps_own_and_assigned_requests_of_a_lead()
    {
        var own = await _w.Raise(_w.Mixed, InternalKind, _w.Delta);
        var assigned = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta, _w.Mixed.EngineerId);
        var led = await _w.Raise(_w.GammaOffice, InternalKind, _w.Alpha);
        var foreign = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta);

        var list = await _w.List(_w.Mixed, "api/EngineerRequest/internal");
        Assert.Superset(new HashSet<Guid> { own, assigned, led }, list);
        Assert.DoesNotContain(foreign, list);
    }

    // ── The role reported to the clients ──────────────────────────────────

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Details_and_feed_report_the_role_in_the_requests_own_department(string kind)
    {
        var ids = new Dictionary<Guid, (string? Role, bool HasLead)>
        {
            [await _w.Raise(Raiser(kind), kind, _w.Alpha)] = (Lead, true),
            [await _w.Raise(Raiser(kind), kind, _w.Gamma)] = (Site, false),
        };
        var beta = await _w.Raise(Raiser(kind), kind, _w.Beta);
        await _w.Reassign(_w.BetaLead, kind, beta, _w.Mixed.EngineerId);
        ids[beta] = (Site, true);

        var feed = await _w.Feed(_w.Mixed);
        foreach (var (id, expected) in ids)
        {
            var details = await _w.Mixed.Http.GetFromJsonAsync<JsonElement>($"api/{Route(kind)}/{id}");
            Assert.Equal(expected.Role, details.GetProperty("myRoleInDepartment").GetString());
            Assert.Equal(expected.HasLead, details.GetProperty("departmentHasTeamLead").GetBoolean());
            Assert.Equal(expected.Role, feed[id].GetProperty("myRoleInDepartment").GetString());
        }
    }

    [Fact]
    public async Task My_departments_and_engineer_picker_report_the_role_per_department()
    {
        var mine = (await _w.Mixed.Http.GetFromJsonAsync<JsonElement>("api/EngineerRequest/my-departments"))
            .EnumerateArray().ToDictionary(d => d.GetProperty("departmentId").GetGuid(), d => d.GetProperty("myRole").GetString());
        Assert.Equal(new Dictionary<Guid, string?> { [_w.Alpha] = Lead, [_w.Beta] = Site, [_w.Gamma] = Site }, mine);

        async Task<string?> RoleIn(Guid department)
        {
            var page = await _w.Admin.Http.GetFromJsonAsync<JsonElement>($"api/Engineer?departmentId={department}&PageIndex=1&PageSize=200");
            return page.GetProperty("items").EnumerateArray()
                .Single(e => e.GetProperty("id").GetGuid() == _w.Mixed.EngineerId).GetProperty("roleInDepartment").GetString();
        }
        Assert.Equal(Lead, await RoleIn(_w.Alpha));
        Assert.Equal(Site, await RoleIn(_w.Beta));
    }

    // ── Acting ────────────────────────────────────────────────────────────

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Leads_only_the_led_department_whatever_is_active(string kind)
    {
        foreach (var active in new[] { _w.Alpha, _w.Beta })
        {
            var mixed = await _w.Switch(_w.Mixed, active);

            var led = await _w.Raise(Raiser(kind), kind, _w.Alpha);
            Assert.True((await _w.AssignByAction(mixed, kind, led, _w.AlphaOffice.EngineerId)).IsSuccessStatusCode);
            Assert.Equal(_w.AlphaOffice.EngineerId, await _w.AssigneeOf(kind, led));
            Assert.True((await _w.Reassign(mixed, kind, led, _w.AlphaSite.EngineerId)).IsSuccessStatusCode);
            Assert.True((await _w.AssignToMe(mixed, kind, led)).IsSuccessStatusCode);
            Assert.Equal(_w.Mixed.EngineerId, await _w.AssigneeOf(kind, led));

            // In Beta they are an ordinary engineer: nothing may change hands.
            var member = await _w.Raise(Raiser(kind), kind, _w.Beta);
            await _w.AssignByAction(mixed, kind, member, _w.BetaOffice.EngineerId);
            await _w.Reassign(mixed, kind, member, _w.BetaOffice.EngineerId);
            await _w.AssignToMe(mixed, kind, member);
            Assert.True((await _w.AssigneeOf(kind, member)).GetValueOrDefault() == Guid.Empty, $"{kind}: a member assigned a request in Beta");
        }
    }

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Takes_an_unassigned_request_in_a_leaderless_department(string kind)
    {
        foreach (var active in new[] { _w.Alpha, _w.Gamma })
        {
            var mixed = await _w.Switch(_w.Mixed, active);
            var id = await _w.Raise(Raiser(kind), kind, _w.Gamma);
            var response = await _w.AssignToMe(mixed, kind, id);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            Assert.Equal(_w.Mixed.EngineerId, await _w.AssigneeOf(kind, id));
        }
    }

    [Theory, MemberData(nameof(AllKinds))]
    public async Task Can_be_assigned_work_as_an_ordinary_engineer(string kind)
    {
        var id = await _w.Raise(Raiser(kind), kind, _w.Beta);
        Assert.True((await _w.AssignByAction(_w.BetaLead, kind, id, _w.Mixed.EngineerId)).IsSuccessStatusCode);
        Assert.Equal(_w.Mixed.EngineerId, await _w.AssigneeOf(kind, id));
        Assert.Equal(HttpStatusCode.OK, await _w.Open(_w.Mixed, kind, id));
    }

    [Fact]
    public async Task Creator_answers_missing_info_and_confirms_receipt_in_the_department_they_lead()
    {
        var id = await _w.Raise(_w.Mixed, EngineerKind, _w.Alpha);

        Task Put(string status, bool delivered) => _w.App.WithDb(async db =>
        {
            var request = await db.EngineerRequests.FirstAsync(r => r.Id == id);
            request.StatusId = _w.Statuses[status];
            request.assignToId = _w.AlphaOffice.EngineerId;
            request.NeedsReceiptConfirmation = delivered;
            (await db.Departmentes.FirstAsync(d => d.Id == _w.Alpha)).RequiresGoodsReceipt = delivered;
            return await db.SaveChangesAsync();
        });

        await Put(MasterStatusCodes.MissingInformation, delivered: false);
        var answer = await _w.Mixed.Http.PutAsync("api/EngineerRequest", new MultipartFormDataContent
        {
            { new StringContent(id.ToString()), "Id" },
            { new StringContent(_w.Alpha.ToString()), "DepartmentId" },
            { new StringContent("d"), "Descreption" },
            { new StringContent("the missing details"), "EngineerRequestNotes[0].note" }
        });
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
        Assert.NotEqual(_w.Statuses[MasterStatusCodes.MissingInformation],
            await _w.App.WithDb(async db => (await db.EngineerRequests.AsNoTracking().FirstAsync(r => r.Id == id)).StatusId));

        await Put(MasterStatusCodes.Completed, delivered: true);
        try
        {
            var receipt = await _w.Mixed.Http.PostAsJsonAsync($"api/EngineerRequest/{id}/receipts",
                new { isPartialReceipt = false, isConfirmed = true, notes = "received" });
            Assert.True(receipt.IsSuccessStatusCode, await receipt.Content.ReadAsStringAsync());
            Assert.False(await _w.App.WithDb(async db => (await db.EngineerRequests.AsNoTracking().FirstAsync(r => r.Id == id)).NeedsReceiptConfirmation));
        }
        finally
        {
            await _w.App.WithDb(async db =>
            {
                (await db.Departmentes.FirstAsync(d => d.Id == _w.Alpha)).RequiresGoodsReceipt = false;
                return await db.SaveChangesAsync();
            });
        }
    }

    [Theory, MemberData(nameof(AllKinds))]
    public async Task New_request_notifies_the_departments_real_lead(string kind)
    {
        foreach (var active in new[] { _w.Alpha, _w.Beta, _w.Gamma })
        {
            await _w.Switch(_w.Mixed, active);

            Assert.Equal(new HashSet<Guid> { _w.Mixed.UserId }, _w.App.Notifications.RecipientsOf(await _w.Raise(Raiser(kind), kind, _w.Alpha)));
            Assert.Equal(new HashSet<Guid> { _w.BetaLead.UserId }, _w.App.Notifications.RecipientsOf(await _w.Raise(Raiser(kind), kind, _w.Beta)));

            // Nobody leads Gamma, so every member hears about it; the mixed user is not its lead.
            var gamma = _w.App.Notifications.RecipientsOf(await _w.Raise(Raiser(kind), kind, _w.Gamma));
            Assert.Contains(_w.Mixed.UserId, gamma);
            Assert.Contains(_w.GammaOffice.UserId, gamma);
        }
    }

    // ── Workflow stages ───────────────────────────────────────────────────

    [Fact]
    public async Task Workflow_stage_is_acted_on_by_the_role_in_the_stages_department()
    {
        // Requests raised to Delta go Beta → Alpha.
        await _w.App.WithDb(async db =>
        {
            var branch = (await db.Departmentes.AsNoTracking().FirstAsync(d => d.Id == _w.Delta)).BranchId;
            db.Set<RequestWorkflow>().Add(new RequestWorkflow
            {
                BranchId = branch, DepartmentId = _w.Delta, RequestType = EngineerKind, NameEn = "wf", NameAr = "wf",
                Stages =
                {
                    new RequestWorkflowStage { Sequence = 1, DepartmentId = _w.Beta, StatusId = _w.Statuses[MasterStatusCodes.New], NameEn = "1", NameAr = "1" },
                    new RequestWorkflowStage { Sequence = 2, DepartmentId = _w.Alpha, StatusId = _w.Statuses[MasterStatusCodes.New], NameEn = "2", NameAr = "2", IsFinal = true }
                }
            });
            return await db.SaveChangesAsync();
        });

        var id = await _w.Raise(_w.Outsider, EngineerKind, _w.Delta);

        async Task<bool> Approve(User user)
        {
            var before = await Stage();
            await user.Http.PostAsync($"api/EngineerRequest/{id}/action", new MultipartFormDataContent { { new StringContent("approve"), "actionType" } });
            return before != await Stage();
        }
        Task<Guid?> Stage() => _w.App.WithDb(async db => (await db.EngineerRequests.AsNoTracking().FirstAsync(r => r.Id == id)).CurrentStageId);

        Assert.NotNull(await Stage());
        Assert.False(await Approve(await _w.Switch(_w.Mixed, _w.Beta)));   // Beta active, but only a member there
        Assert.True(await Approve(_w.BetaLead));

        var mixed = await _w.Switch(_w.Mixed, _w.Beta);                    // Beta still active, Alpha is the stage
        var state = await mixed.Http.GetFromJsonAsync<JsonElement>($"api/EngineerRequest/{id}/workflow");
        Assert.True(state.GetProperty("canApprove").GetBoolean());
        Assert.False(await Approve(_w.BetaLead));
        Assert.True(await Approve(mixed));
    }

    // ── Administration ────────────────────────────────────────────────────

    [Fact]
    public async Task Mixed_roles_are_refused_until_the_setting_is_on()
    {
        _w.AllowMixedRoles(false);
        try
        {
            var refused = await _w.TryCreate("refused", null, (_w.Beta, Site), (_w.Epsilon, Lead));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("MixedDepartmentRoles", await refused.Content.ReadAsStringAsync());
            Assert.False(await _w.App.WithDb(db => db.Users.AnyAsync(u => u.Email == "refused@tests.local")));

            // The same role in several departments keeps working, and so do existing mixed users.
            await _w.Create("uniform", (_w.Beta, Site), (_w.Gamma, Site));
            Assert.Equal(new HashSet<string> { Site, Lead }, (await _w.SignIn(_w.Mixed.Name)).TokenRoles);
        }
        finally { _w.AllowMixedRoles(true); }
    }

    [Fact]
    public async Task Invalid_role_combinations_are_refused()
    {
        async Task Refused(string code, IEnumerable<string>? global, params (Guid, string)[] departments)
        {
            var response = await _w.TryCreate("bad", global, departments);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(code, await response.Content.ReadAsStringAsync());
        }
        await Refused("DuplicateDepartment", null, (_w.Beta, Site), (_w.Beta, Office));
        await Refused("InvalidDepartmentRole", null, (_w.Beta, RoleNames.Admin));
        await Refused("RoleMismatch", new[] { Office }, (_w.Beta, Site), (_w.Gamma, Site));
        await Refused("ManagerExists", null, (_w.Gamma, Site), (_w.Beta, Lead));     // Beta already has a lead
        await Refused("ManagerExists", null, (_w.Gamma, Site), (_w.Alpha, Lead));    // led by the mixed user, whatever is active
    }

    [Fact]
    public async Task A_client_sending_only_one_of_the_roles_still_saves_all_of_them()
    {
        var response = await _w.TryCreate("partial", new[] { Lead }, (_w.Beta, Site), (_w.Epsilon, Lead));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var user = await _w.SignIn("partial@tests.local");
        Assert.Equal(new HashSet<string> { Site, Lead }, user.TokenRoles);
        await _w.Admin.Http.DeleteAsync($"api/Engineer/{user.EngineerId}");
    }

    [Fact]
    public async Task Editing_a_mixed_engineer_works_and_changing_back_removes_the_powers()
    {
        var user = await _w.Create("edited", (_w.Beta, Site), (_w.Epsilon, Lead));

        // Active department is the member one, which has its own lead: must not read as a takeover.
        var same = await _w.TryUpdate(user, _w.Beta, (_w.Beta, Site), (_w.Epsilon, Lead));
        Assert.True(same.IsSuccessStatusCode, await same.Content.ReadAsStringAsync());

        var back = await _w.TryUpdate(user, _w.Epsilon, (_w.Beta, Site), (_w.Epsilon, Site));
        Assert.True(back.IsSuccessStatusCode, await back.Content.ReadAsStringAsync());

        user = await _w.SignIn(user.Name);
        Assert.Equal(new HashSet<string> { Site }, user.TokenRoles);
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Epsilon);
        var details = await user.Http.GetFromJsonAsync<JsonElement>($"api/EngineerRequest/{id}");
        Assert.Equal(Site, details.GetProperty("myRoleInDepartment").GetString());
        Assert.False(details.GetProperty("departmentHasTeamLead").GetBoolean());
    }

    [Fact]
    public async Task Removing_the_led_department_removes_the_lead_at_once()
    {
        var user = await _w.Create("removed", (_w.Beta, Site), (_w.Epsilon, Lead));
        Assert.Equal(_w.Epsilon, user.ActiveDepartment);

        var response = await _w.Admin.Http.DeleteAsync($"api/Engineer/{user.EngineerId}/departments/{_w.Epsilon}");
        Assert.True(response.IsSuccessStatusCode);

        // Same token as before: the powers must be gone without waiting for a new sign-in.
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Epsilon);
        Assert.Equal(HttpStatusCode.NotFound, await _w.Open(user, InternalKind, id));
        Assert.False((await _w.Reassign(user, InternalKind, id, user.EngineerId)).IsSuccessStatusCode
                     && await _w.AssigneeOf(InternalKind, id) == user.EngineerId);
        Assert.Equal(new HashSet<string> { Site }, (await _w.SignIn(user.Name)).TokenRoles);
    }

    // ── Accounts that predate department rows ─────────────────────────────

    [Fact]
    public async Task Legacy_lead_without_department_rows_still_leads()
    {
        var user = await _w.Create("legacy", (_w.Epsilon, Lead));
        await _w.App.WithDb(db => db.EngineerDepartments.Where(ed => ed.EngineerId == user.EngineerId).ExecuteDeleteAsync());
        user = await _w.SignIn(user.Name);
        Assert.Equal(new HashSet<string> { Lead }, user.TokenRoles);

        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Epsilon);
        Assert.Contains(user.UserId, _w.App.Notifications.RecipientsOf(id));
        var details = await user.Http.GetFromJsonAsync<JsonElement>($"api/EngineerRequest/{id}");
        Assert.Equal(Lead, details.GetProperty("myRoleInDepartment").GetString());
        Assert.True((await _w.Reassign(user, InternalKind, id, _w.Outsider.EngineerId)).IsSuccessStatusCode);
        Assert.Equal(_w.Outsider.EngineerId, await _w.AssigneeOf(InternalKind, id));

        await _w.Admin.Http.DeleteAsync($"api/Engineer/{user.EngineerId}");
    }

    // ── Reports ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Reports_cover_the_led_department_whatever_is_active()
    {
        var id = await _w.Raise(_w.Outsider, EngineerKind, _w.Alpha);
        await _w.Reassign(_w.Mixed, EngineerKind, id, _w.AlphaOffice.EngineerId);

        string? first = null;
        foreach (var active in new[] { _w.Alpha, _w.Beta })
        {
            var mixed = await _w.Switch(_w.Mixed, active);
            var report = await (await mixed.Http.GetAsync("api/EngineerRequestAnalysis/assignee-performance")).Json();
            Assert.True(report.GetProperty("totalAssignedRequests").GetInt32() > 0);
            Assert.Equal(first ??= report.ToString(), report.ToString());
        }

        // Listed as a site engineer of Beta, never of the department they lead.
        async Task<bool> ListedAsSiteEngineerOf(Guid department) =>
            (await _w.Admin.Http.GetStringAsync($"api/performance/site-analytics?DepartmentId={department}")).Contains(_w.Mixed.EngineerId.ToString());
        Assert.True(await ListedAsSiteEngineerOf(_w.Beta));
        Assert.False(await ListedAsSiteEngineerOf(_w.Alpha));
    }
}
