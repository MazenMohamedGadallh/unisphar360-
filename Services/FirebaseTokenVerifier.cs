using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace UniSphere.Api.Services;

public record FirebaseIdentity(string Uid, string? Email, bool EmailVerified, string? Name, string Provider);

public interface IFirebaseTokenVerifier
{
    bool IsConfigured { get; }
    // Null when the token is not a valid, unexpired ID token for this Firebase project.
    Task<FirebaseIdentity?> VerifyAsync(string idToken);
}

// Checks a Firebase ID token the way Firebase documents: Google's signing keys, issuer and audience = project.
public class FirebaseTokenVerifier : IFirebaseTokenVerifier
{
    private readonly string _projectId;
    private readonly ConfigurationManager<OpenIdConnectConfiguration>? _keys;
    private readonly JsonWebTokenHandler _handler = new();

    public FirebaseTokenVerifier(IConfiguration config)
    {
        _projectId = config["Firebase:ProjectId"] ?? "";
        if (IsConfigured)
            _keys = new ConfigurationManager<OpenIdConnectConfiguration>(
                $"https://securetoken.google.com/{_projectId}/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever { RequireHttps = true });
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_projectId);

    public async Task<FirebaseIdentity?> VerifyAsync(string idToken)
    {
        if (_keys is null || string.IsNullOrWhiteSpace(idToken)) return null;
        var oidc = await _keys.GetConfigurationAsync(CancellationToken.None);
        var result = await _handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = $"https://securetoken.google.com/{_projectId}",
            ValidAudience = _projectId,
            IssuerSigningKeys = oidc.SigningKeys,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2)
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt || string.IsNullOrEmpty(jwt.Subject)) return null;

        jwt.TryGetPayloadValue<string>("email", out var email);
        jwt.TryGetPayloadValue<bool>("email_verified", out var verified);
        jwt.TryGetPayloadValue<string>("name", out var name);
        var provider = jwt.TryGetPayloadValue<Dictionary<string, object>>("firebase", out var fb)
            && fb.TryGetValue("sign_in_provider", out var p) ? p?.ToString() ?? "" : "";
        return new FirebaseIdentity(jwt.Subject, email, verified, name, provider);
    }
}
