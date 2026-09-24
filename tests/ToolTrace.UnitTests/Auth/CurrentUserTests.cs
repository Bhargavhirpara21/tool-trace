using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.UnitTests.Api;

namespace ToolTrace.UnitTests.Auth;

/// <summary>
/// The actor rule behind <c>AssignedByUserId</c> and <c>MeasuredByUserId</c>: the acting user is the <c>sub</c> claim of
/// the validated token, and nothing else. The pipeline test proves that <c>sub</c> survives token validation unmapped.
/// </summary>
public sealed class CurrentUserTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    [Fact]
    public void The_user_id_is_the_sub_claim()
    {
        ClaimsPrincipal user = Principal(
            new Claim(JwtRegisteredClaimNames.Sub, "user-42"),
            new Claim(ClaimTypes.NameIdentifier, "not-this-one"),
            new Claim(JwtRegisteredClaimNames.Email, "someone@tooltrace.demo"));

        Assert.Equal("user-42", user.GetUserId());
    }

    [Theory]
    [InlineData(ClaimTypes.NameIdentifier)]
    [InlineData(JwtRegisteredClaimNames.Email)]
    [InlineData("userId")]
    public void A_principal_without_sub_is_refused_even_with_another_id_claim(string otherClaim)
    {
        ClaimsPrincipal user = Principal(new Claim(otherClaim, "user-42"));

        Assert.Throws<InvalidOperationException>(() => user.GetUserId());
    }

    [Fact]
    public void A_blank_sub_is_refused()
    {
        ClaimsPrincipal user = Principal(new Claim(JwtRegisteredClaimNames.Sub, "  "));

        Assert.Throws<InvalidOperationException>(() => user.GetUserId());
    }

    [Fact]
    public void An_anonymous_principal_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => new ClaimsPrincipal(new ClaimsIdentity()).GetUserId());

    [Fact]
    public async Task The_acting_user_on_the_real_pipeline_is_the_tokens_subject()
    {
        AccessToken token = app.Tokens.Create(WellKnownUserIds.Operator, "operator@tooltrace.demo", [RoleNames.Operator]);
        using HttpRequestMessage request = new(HttpMethod.Get, "/test/actor");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        using HttpResponseMessage response = await app.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WellKnownUserIds.Operator, await response.Content.ReadAsStringAsync());
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "Bearer"));
}
