namespace Sencilla.Authentication;

/// <summary>
/// A redirect sign-in the app registered: the provider key its accounts are linked under (<c>google</c>), the
/// ASP.NET scheme a host challenges to start it (<c>Google</c>) and the client id the provider issued this deployment
/// — public by nature, every redirect carries it in its address — which a browser opens the provider's own prompt
/// with (Google's «Continue as…»). Served, in registration order, by <c>GET {BasePath}/providers</c>.
/// </summary>
public sealed record RedirectSignInProvider(string Provider, string Scheme, string ClientId);
