using Tessio.Verifier.AspNetCore;
using Tessio.Verifier.OpenId4Vp;

namespace miEUDIverifier.Services.Tessio;

/// <summary>
/// What a deployment must supply to verify presentations in process, with no verifier backend.
/// </summary>
/// <remarks>
/// Three of these are not optional and have no sensible default, because they are what makes this
/// application the verifier rather than a client of one: the access certificate it signs requests
/// with, the registration certificate that says what it may ask for, and the issuer's trust anchors
/// that decide whose credentials it believes.
/// </remarks>
public sealed class InProcessVerifierOptions
{
    /// <summary>
    /// The publicly reachable base URL, as the wallet sees it. Not localhost: the wallet fetches the
    /// request object and posts the response over the internet.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Where the wallet-facing endpoints are hosted, relative to the base URL.</summary>
    public string RoutePrefix { get; set; } = "/verify";

    /// <summary>
    /// PKCS#12 holding the relying-party access certificate, its private key and its issuing CA.
    /// The SHA-256 over the leaf's DER is the <c>x509_hash</c> client identifier the wallet pins the
    /// request to.
    /// </summary>
    public string AccessCertificatePath { get; set; } = string.Empty;

    /// <summary>The PKCS#12 password, or null when it has none.</summary>
    public string? AccessCertificatePassword { get; set; }

    /// <summary>
    /// The registration certificate as the issuing authority delivers it: a compact JWT whose
    /// <c>typ</c> header is <c>rc-wrp+jwt</c>. Sent verbatim, because the wallet verifies a
    /// signature over these exact bytes. Takes precedence over
    /// <see cref="RegistrationCertificatePath"/>.
    /// </summary>
    public string? RegistrationCertificate { get; set; }

    /// <summary>A file holding the registration certificate, when it is not supplied inline.</summary>
    public string? RegistrationCertificatePath { get; set; }

    /// <summary>
    /// A folder of the PID issuer's CA certificates (<c>.pem</c>, <c>.crt</c>, <c>.cer</c>,
    /// <c>.der</c>). Without them a presentation verifies cryptographically and is still untrusted.
    /// </summary>
    public string IssuerTrustAnchorDirectory { get; set; } = string.Empty;

    /// <summary>The mdoc doctype to request.</summary>
    public string DocType { get; set; } = "eu.europa.ec.eudi.pid.1";

    /// <summary>
    /// The namespace the requested elements live in. For the EUDI PID this equals the doctype.
    /// </summary>
    public string MdocNamespace { get; set; } = "eu.europa.ec.eudi.pid.1";

    /// <summary>
    /// The attributes to request, or null for <see cref="DefaultRequestedClaims"/>. Must stay within
    /// what the registration certificate grants: one attribute more and the German wallet drops the
    /// request with no consent screen, which looks like a certificate fault and is not one.
    /// </summary>
    /// <remarks>
    /// Null rather than pre-filled, and that is not a style choice. .NET's configuration binder
    /// ADDS to a collection property that already holds items instead of replacing it, so a
    /// pre-filled default plus three claims in appsettings.json produced a request for ten. In this
    /// domain that is not a cosmetic bug: asking for more than the registration certificate grants
    /// makes the wallet refuse silently. Null cannot be appended to, so what is configured is what
    /// is requested.
    /// </remarks>
    public IReadOnlyList<string>? RequestedClaims { get; set; }

    /// <summary>
    /// What <see cref="RequestedClaims"/> falls back to: the seven PID attributes this project's
    /// registration certificate covers.
    /// </summary>
    public static IReadOnlyList<string> DefaultRequestedClaims { get; } =
    [
        "family_name",
        "given_name",
        "birth_date",
        "place_of_birth",
        "nationality",
        "issuing_authority",
        "issuing_country",
    ];

    /// <summary>How the wallet answers. The German wallet uses the HAIP default, encrypted.</summary>
    public ResponseMode ResponseMode { get; set; } = ResponseMode.DirectPostJwt;

    /// <summary>How long a request and its session stay valid.</summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether to check the credential's revocation status. <b>Off by default, and that is a real
    /// gap rather than a preference:</b> with it off this path answers "was validly issued", not
    /// "is valid now", so a revoked PID is accepted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Turning it on makes every German PID presentation fail with <c>status_invalid</c>: "The top
    /// of the MSO revocation list's chain was not issued by the credential's Document Signer's
    /// issuer, by name and authority key identifier."
    /// </para>
    /// <para>
    /// That is not a library defect. EAA-6.2.10.1-06.2 (Implementing Regulation (EU) 2024/2979,
    /// Annex II as replaced by (EU) 2026/1731) requires the top of the status list's chain to be
    /// signed by whatever signed the Document Signer. The German PID test issuer signs the two under
    /// sibling CAs under one root -- PID-Signer Test CA 1-26-1 and PID-Status-List-Signer Test CA
    /// 1-26-2 -- so the rule cannot hold however the trust anchors are configured, because it
    /// compares issuer names and signatures rather than reachability within a trust list. Adding the
    /// status list CA to the trust store, which is what the error makes one try first, changes
    /// nothing.
    /// </para>
    /// <para>
    /// The regulation leaves an issuer two ways to use a separate status list CA: carry the
    /// <c>certificate</c> element in the MSO's revocation reference (-06.1), which anchors the list
    /// on its own, or sign the list under the CA that signs its Document Signers. This PID does
    /// neither. Upstream confirmed that reading (Tessio issue 192): the issuer is out of line, the
    /// library keeps the strict rule, and no option to relax it will be added. So this stays off
    /// until the PID provider changes, not until Tessio does. Meanwhile the backend path is the one
    /// that checks revocation.
    /// </para>
    /// </remarks>
    public bool CheckRevocation { get; set; }

    /// <summary>
    /// Only for a local smoke test with a throwaway key. HAIP 1.0 section 5 says the certificate
    /// signing the request must not be self-signed, and a real wallet enforces it.
    /// </summary>
    public bool AllowSelfSignedAccessCertificate { get; set; }

    /// <summary>
    /// The page the holder's phone lands on after the wallet has handed over the data, as a
    /// complete HTML document. Null keeps the underlying library's own page.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Worth setting for anything running under its own name. After a presentation the wallet opens
    /// the verifier's return page on the phone, and the library's default carries the library's
    /// name and lists the disclosed attributes — which is a reasonable demo page and the wrong page
    /// for a deployment whose users expect to see the deployment.
    /// </para>
    /// <para>
    /// The value is written to the response as given, so it must be the deployment's own markup and
    /// not anything built from user input. It is served for any
    /// <c>{RoutePrefix}/{session}/return</c> request.
    /// </para>
    /// <para>
    /// What this gives up: the library's page also redeems the same-device response code. A
    /// cross-device flow — a QR code on a screen, scanned by a phone — holds nothing to redeem, so
    /// nothing is lost there. A deployment doing same-device verification should leave this unset.
    /// </para>
    /// </remarks>
    public string? ReturnPageHtml { get; set; }

    /// <summary>
    /// Whether the phone is sent to a page at all after a cross-device presentation. Defaults to
    /// <see cref="ReturnRedirect.Always"/>, which is what every release up to 2.2.0 did.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Passed through to the library (<c>VerifierOptions.ReturnRedirect</c>, Tessio 0.40.0).
    /// <see cref="ReturnRedirect.Always"/> answers every processed response with a redirect, so
    /// after a QR code scan the wallet opens the return page on the phone: the library's, or
    /// <see cref="ReturnPageHtml"/> where it is set.
    /// </para>
    /// <para>
    /// <see cref="ReturnRedirect.SameDeviceOnly"/> answers a cross-device response with no
    /// redirect, so the phone is given no page to open and <see cref="ReturnPageHtml"/> is never
    /// shown after a scan. What the holder sees then is the wallet's own business. The cost is
    /// that the answer tells the wallet which flow it is in. A same-device session keeps its
    /// redirect either way, because HAIP 1.0 section 5.1 requires it.
    /// </para>
    /// </remarks>
    public ReturnRedirect ReturnRedirect { get; set; } = ReturnRedirect.Always;

    /// <summary>
    /// Throws when something required is missing, naming the setting. Called at startup so a
    /// misconfiguration stops the process instead of the first wallet to scan a code.
    /// </summary>
    public void Validate()
    {
        Require(PublicBaseUrl, nameof(PublicBaseUrl));
        Require(AccessCertificatePath, nameof(AccessCertificatePath));
        Require(IssuerTrustAnchorDirectory, nameof(IssuerTrustAnchorDirectory));

        if (!Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var baseUrl))
        {
            throw new InvalidOperationException(
                $"'{nameof(PublicBaseUrl)}' must be an absolute URL, and '{PublicBaseUrl}' is not.");
        }

        if (baseUrl.IsLoopback)
        {
            throw new InvalidOperationException(
                $"'{nameof(PublicBaseUrl)}' is a loopback address ('{PublicBaseUrl}'). The wallet "
                + "fetches the request object and posts the response over the internet, so it must "
                + "be an address the phone can reach.");
        }

        if (string.IsNullOrWhiteSpace(RegistrationCertificate)
            && string.IsNullOrWhiteSpace(RegistrationCertificatePath))
        {
            throw new InvalidOperationException(
                $"Either '{nameof(RegistrationCertificate)}' or '{nameof(RegistrationCertificatePath)}' "
                + "must be set. The German wallet drops a request that carries none.");
        }

        // Empty is refused, null is not: null means "use the default", an empty list means a caller
        // built one and lost its contents on the way, which would ask the wallet for nothing.
        if (RequestedClaims is { Count: 0 })
        {
            throw new InvalidOperationException(
                $"'{nameof(RequestedClaims)}' is empty, so the wallet would be asked for nothing. "
                + $"Leave it unset for the default ({nameof(DefaultRequestedClaims)}).");
        }

        if (!Directory.Exists(IssuerTrustAnchorDirectory))
        {
            throw new InvalidOperationException(
                $"The trust anchor directory '{IssuerTrustAnchorDirectory}' does not exist.");
        }

        if (!File.Exists(AccessCertificatePath))
        {
            throw new InvalidOperationException(
                $"The access certificate '{AccessCertificatePath}' does not exist.");
        }

        if (RegistrationCertificatePath is { Length: > 0 } path
            && string.IsNullOrWhiteSpace(RegistrationCertificate)
            && !File.Exists(path))
        {
            throw new InvalidOperationException($"The registration certificate '{path}' does not exist.");
        }
    }

    private static void Require(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"'{name}' is required for the in-process verifier.");
        }
    }
}
