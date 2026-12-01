namespace Sencilla.Authentication;

/// <summary>
/// Which redirect sign-ins the app offers, so a client shows a button only for those: <c>GET {BasePath}/providers</c>,
/// anonymous, answers <c>[{ "provider": "google", "scheme": "Google", "clientId": "…" }, …]</c> in registration order
/// (<c>[]</c> when none). A host challenges the <c>scheme</c> to start one; a browser opens the provider's own prompt
/// with the <c>clientId</c>, so one web build serves every deployment's registration.
/// </summary>
public sealed class ProvidersEndpoint(IOptions<AuthApiOptions> api, IEnumerable<RedirectSignInProvider> providers) : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet(api.Value.BasePath + "/providers", GetProviders).AllowAnonymous().WithName("AuthProviders");

    public IResult GetProviders() => Results.Ok(providers);
}
