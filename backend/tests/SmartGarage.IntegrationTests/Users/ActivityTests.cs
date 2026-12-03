using System.Net;
using FluentAssertions;
using SmartGarage.Application.Common;
using SmartGarage.Application.Dtos.Activity;
using SmartGarage.Application.Dtos.Dashboard;
using SmartGarage.Application.Dtos.Employees;
using SmartGarage.IntegrationTests.Support;
using Xunit;

namespace SmartGarage.IntegrationTests.Users;

[Collection(ApiTestGroup.Name)]
public sealed class ActivityTests
{
    private readonly HttpClient _client;

    public ActivityTests(ApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task UserOverview_CountsWhatTheCustomerHas_AndListsWhatTheyDid()
    {
        var admin = (await _client.LoginAsync("admin")).AccessToken;
        var (customer, _) = await _client.RegisterNewCustomerAsync();
        var vehicle = await _client.CreateVehicleAsync(customer.AccessToken);
        var serviceId = (await _client.GetServicesForAsync(vehicle.EngineTypeId, customer.AccessToken))[0].Id;
        var booked = await _client.BookAsync(customer.AccessToken, vehicle.Id, TestData.Slot(20, 11), serviceId);

        var url = $"/api/users/{customer.User.Id}/overview";
        (await _client.GetAsync(url, customer.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var overview = await (await _client.GetAsync(url, admin)).ReadAsync<UserOverviewResponse>();

        overview.VehicleCount.Should().Be(1);
        overview.AppointmentCount.Should().Be(1);
        overview.ActiveAppointmentCount.Should().Be(1);
        overview.CompletedAppointmentCount.Should().Be(0);
        overview.PaymentCount.Should().Be(0);
        overview.RecentActivity.Select(a => a.Kind).Should().Contain(
            [ActivityKinds.Registration, ActivityKinds.Vehicle, ActivityKinds.Booking]);
        overview.RecentActivity.Should().Contain(a => a.AppointmentId == booked.Id);
        overview.RecentActivity.Select(a => a.AtUtc).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task EmployeeOverview_ShowsAssignedWork_ToTheAdministratorOnly()
    {
        var admin = (await _client.LoginAsync("admin")).AccessToken;
        var employee = (await _client.LoginAsync("employee")).AccessToken;
        var mechanic = (await (await _client.GetAsync("/api/employees?search=Adnan", admin))
            .ReadAsync<PagedResult<EmployeeResponse>>()).Items.Single();
        var url = $"/api/employees/{mechanic.Id}/overview";

        (await _client.GetAsync(url, employee)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var overview = await (await _client.GetAsync(url, admin)).ReadAsync<EmployeeOverviewResponse>();
        overview.CompletedJobs.Should().Be(mechanic.CompletedJobs);
        overview.AssignedTotal.Should().BeGreaterThanOrEqualTo(overview.CompletedJobs + overview.AssignedOpen);
        overview.UpcomingWork.Select(w => w.ScheduledStartUtc).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Dashboard_ListsRecentActivity_WithPaymentsForAdministratorsOnly()
    {
        var admin = (await _client.LoginAsync("admin")).AccessToken;
        var employee = (await _client.LoginAsync("employee")).AccessToken;

        var forAdmin = await (await _client.GetAsync("/api/dashboard", admin)).ReadAsync<DashboardResponse>();
        var forEmployee = await (await _client.GetAsync("/api/dashboard", employee)).ReadAsync<DashboardResponse>();

        forAdmin.RecentActivity.Should().NotBeEmpty();
        forAdmin.RecentActivity.Select(a => a.AtUtc).Should().BeInDescendingOrder();
        forEmployee.RecentActivity.Should().NotContain(a => a.Kind == ActivityKinds.Payment);
    }
}
