using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using Tessio.Verifier.OpenId4Vp;

namespace miEUDIverifier.Services.Tessio;

/// <summary>
/// Builds the signed request object for the German EUDI Wallet: Tessio's own builder, with the
/// registration certificate the wallet insists on carried in <c>verifier_info</c>.
/// </summary>
/// <remarks>
/// <para>
/// Up to package 2.2.0 this class took the library's request object apart and signed it again with
/// <c>verifier_info</c> added, because no Tessio release up to 0.39.0 could put the claim inside the
/// signature. Tessio 0.47.0 can (<c>PresentationRequestOptions.VerifierInfoJson</c>, upstream pull
/// request 271), so the library now signs the claim itself and nothing here touches a signature.
/// </para>
/// <para>
/// What the class still does is bind three things that belong together: the access certificate
/// that signs, the <c>x509_hash</c> client identifier that certificate produces, and the
/// registration certificate issued for it. The engine reads <see cref="ClientId"/> from here, and
/// every request carries the same <c>verifier_info</c> without each caller having to supply it.
/// </para>
/// <para>
/// Delegating to <see cref="SignedPresentationRequestBuilder"/> rather than assembling the request
/// is deliberate. An earlier version owned a copy of the claim set and the JOSE header, and that
/// copy put a single certificate in <c>x5c</c> where HAIP 1.0 section 5 and ETSI TS 119 472-2 clause
/// 6.4.2 require the access certificate <em>and its path up to, but excluding, the trust
/// anchor</em>. With the library building it, the header, the chain and every claim are the
/// library's, and a member it gains in a later release arrives here for free.
/// </para>
/// </remarks>
public sealed class RegistrationCertificateRequestBuilder : IPresentationRequestBuilder, IDisposable
{
    /// <summary>
    /// The <c>verifier_info</c> format identifier for a registration certificate, as the EUDI
    /// reference implementation sends it and the German wallet reads it.
    /// </summary>
    public const string RegistrationCertificateFormat = "registration_cert";

    private readonly SignedPresentationRequestBuilder _inner;
    private readonly ECDsa _signingKey;

    /// <param name="accessCertificateChain">
    /// The relying-party access certificate first, then each certificate that issued the one
    /// before it, stopping before the trust anchor. The first one must hold the private key; the
    /// SHA-256 over its DER is the <c>x509_hash</c> client identifier.
    /// </param>
    /// <param name="registrationCertificate">
    /// The registration certificate as the issuing authority delivers it: a compact JWT whose
    /// <c>typ</c> header is <c>rc-wrp+jwt</c>. Sent verbatim, because the wallet verifies a
    /// signature over these exact bytes.
    /// </param>
    /// <param name="requestUriBase">
    /// Where the host serves the JAR, publicly reachable. The request id is the last segment of
    /// the request URI the library produces under it.
    /// </param>
    /// <param name="lifetime">How long a request stays valid when the caller names no lifetime.</param>
    /// <param name="allowSelfSignedAccessCertificate">
    /// Only for a local smoke test with a throwaway key. HAIP 1.0 section 5 says the certificate
    /// signing the request must not be self-signed, and a real wallet enforces it.
    /// </param>
    public RegistrationCertificateRequestBuilder(
        IReadOnlyList<X509Certificate2> accessCertificateChain,
        string registrationCertificate,
        Uri requestUriBase,
        TimeSpan lifetime,
        bool allowSelfSignedAccessCertificate = false)
    {
        ArgumentNullException.ThrowIfNull(accessCertificateChain);
        ArgumentNullException.ThrowIfNull(requestUriBase);
        if (accessCertificateChain.Count == 0)
        {
            throw new ArgumentException("The access certificate chain is empty.", nameof(accessCertificateChain));
        }

        if (string.IsNullOrWhiteSpace(registrationCertificate))
        {
            throw new ArgumentException(
                "An empty registration certificate is not one. The German wallet drops a request without it.",
                nameof(registrationCertificate));
        }

        var leaf = accessCertificateChain[0];
        _signingKey = leaf.GetECDsaPrivateKey()
            ?? throw new ArgumentException(
                leaf.HasPrivateKey
                    ? "The access certificate's private key is not an EC key, so it cannot sign ES256."
                    : "The access certificate has no private key, so it cannot sign the request object.",
                nameof(accessCertificateChain));

        // SPEC: OpenID4VP 1.0 section 5.1. verifier_info is a non-empty array of attestations about
        // the verifier. The reference implementation sends one element for the registration
        // certificate, with the certificate as an opaque string. A JSON string carries a compact JWT
        // unchanged, so the bytes the wallet verifies are the bytes the authority issued.
        VerifierInfoJson = new JsonArray(
            new JsonObject
            {
                ["format"] = RegistrationCertificateFormat,
                ["data"] = registrationCertificate.Trim(),
            }).ToJsonString();

        // The library checks the chain's shape here, in the constructor: ordered, linked, the leaf
        // not a CA and not self-signed, the trust anchor left out. A misconfigured certificate
        // therefore fails at startup instead of silently at the wallet.
        _inner = new SignedPresentationRequestBuilder(new PresentationRequestBuilderOptions
        {
            SigningCredentials = new SigningCredentials(
                new ECDsaSecurityKey(_signingKey), SecurityAlgorithms.EcdsaSha256),
            SigningCertificateChain = accessCertificateChain,
            AllowSelfSignedSigningCertificate = allowSelfSignedAccessCertificate,
            RequestUriBase = requestUriBase,
            DefaultRequestLifetime = lifetime,

            // AuthorizationEndpoint is left at the library's "openid4vp://authorize", which yields
            // openid4vp://authorize/?client_id=... The reference implementation hands the German
            // wallet openid4vp://?client_id=... instead, with no host. The scheme is what decides
            // which app opens a deep link, so both reach the wallet, and the query it parses is
            // identical. Setting this to "openid4vp://" does NOT reproduce the other form: the
            // builder puts it through System.Uri, which normalises the empty authority to
            // openid4vp:///?... -- three slashes, a shape neither implementation sends. If the
            // wallet ever refuses to open the link, that is the knob, but it needs a raw string
            // rather than a Uri to be useful.
        });

        ClientId = ClientIdentifier.X509Hash(leaf);
    }

    /// <summary>The <c>x509_hash</c> client identifier this builder's access certificate produces.</summary>
    public string ClientId { get; }

    /// <summary>
    /// The <c>verifier_info</c> every request from this builder carries: one element of format
    /// <see cref="RegistrationCertificateFormat"/> holding the registration certificate.
    /// </summary>
    public string VerifierInfoJson { get; }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// The options already carry a <c>VerifierInfoJson</c>. This builder supplies its own, and
    /// replacing the caller's without a word would drop an attestation the caller meant to send.
    /// </exception>
    public Task<PresentationRequest> BuildAsync(
        PresentationRequestOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.VerifierInfoJson is not null)
        {
            throw new InvalidOperationException(
                "The request options already carry verifier_info. This builder adds the registration "
                + "certificate itself; build the request with SignedPresentationRequestBuilder to send "
                + "attestations of your own.");
        }

        return _inner.BuildAsync(
            options with { ClientId = ClientId, VerifierInfoJson = VerifierInfoJson }, ct);
    }

    /// <inheritdoc />
    public void Dispose() => _signingKey.Dispose();
}
