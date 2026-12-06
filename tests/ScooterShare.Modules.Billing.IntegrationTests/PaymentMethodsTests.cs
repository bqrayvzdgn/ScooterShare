using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ScooterShare.Modules.Billing.Payments;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Billing.IntegrationTests;

/// <summary><c>/payment-methods</c> through HTTP, auth and the real database.</summary>
[Collection(BillingApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PaymentMethodsTests(BillingApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "billing");
    private readonly BillingTestData _data = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Post_WhenTokenIsValid_RegistersTheFirstCardAsDefault()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var card = (await response.Content.ReadFromJsonAsync<CardDto>(Ct))!;
        card.Brand.ShouldBe("visa");
        card.Last4.ShouldBe("4242");
        card.IsDefault.ShouldBeTrue();
    }

    [Fact]
    public async Task Post_WhenTheSameCardIsAddedAgain_ReturnsTheExistingOne()
    {
        // Arrange: a client retrying after a lost response
        var http = await CreateSignedInClientAsync();
        var first = await (await http.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct)).Content.ReadFromJsonAsync<CardDto>(Ct);

        // Act
        var again = await http.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct);

        // Assert
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<CardDto>(Ct))!.Id.ShouldBe(first!.Id);
        (await _data.QueryAsync(db => db.PaymentMethods.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Get_ListsTheRidersCardsDefaultFirst()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();
        await http.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct);
        await http.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.MastercardToken }, Ct);
        var other = await CreateSignedInClientAsync();
        await other.PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct);

        // Act
        var list = await http.GetFromJsonAsync<CardListDto>("/payment-methods", Ct);

        // Assert: only this rider's cards; the second one is not the default; adding a card created the customer
        // (counting all customers would race with UserRegistered events of earlier tests arriving late)
        list!.PaymentMethods.Select(c => (c.Brand, c.IsDefault)).ShouldBe([("visa", true), ("mastercard", false)]);
        var me = new UserId((await http.GetFromJsonAsync<MeDto>("/users/me", Ct))!.Id);
        (await _data.QueryAsync(db => db.Customers.AnyAsync(c => c.UserId == me, Ct))).ShouldBeTrue();
    }

    [Theory]
    [InlineData("tok_unknown")]
    [InlineData("")]
    public async Task Post_WhenTokenIsNotAValidCard_ReturnsBadRequest(string token)
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.PostAsJsonAsync("/payment-methods", new { token }, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("billing.invalid_card_token");
    }

    [Fact]
    public async Task Post_WhenNotSignedIn_ReturnsUnauthorized()
    {
        // Act
        var response = await fixture.CreateClient().PostAsJsonAsync("/payment-methods", new { token = FakePaymentProvider.VisaToken }, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var http = fixture.CreateClient();
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<TokenDto>(Ct))!.AccessToken;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private sealed record TokenDto(string AccessToken);

    private sealed record MeDto(Guid Id);

    private sealed record CardDto(Guid Id, string Brand, string Last4, bool IsDefault);

    private sealed record CardListDto(IReadOnlyList<CardDto> PaymentMethods);
}
