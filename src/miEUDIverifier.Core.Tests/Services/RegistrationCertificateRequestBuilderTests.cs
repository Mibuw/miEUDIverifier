using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using miEUDIverifier.Services.Tessio;
using Tessio.Verifier.OpenId4Vp;
using Xunit;

namespace miEUDIverifier.Tests.Services;

/// <summary>
/// Tests for the request object the German EUDI Wallet is sent.
/// </summary>
/// <remarks>
/// <para>
/// The wallet drops a request with no consent screen when the registration certificate is missing
/// or altered, and from the verifier's side that looks like a trust failure. So what is pinned here
/// is the part a wallet checks first: <c>verifier_info</c> inside the signed payload, the
/// certificate in it byte for byte, and a signature the access certificate's key verifies.
/// </para>
/// <para>
/// The access certificate is a throwaway issued by a throwaway CA, so the chain has the shape the
/// library insists on (a leaf that is not a CA and not self-signed) without any real key.
/// </para>
/// </remarks>
public sealed class RegistrationCertificateRequestBuilderTests : IDisposable
{
    // Shaped like a compact JWT. The builder never parses it, and must not: the wallet verifies a
    // signature over exactly these characters.
    private const string RegistrationCertificate =
        "eyJ0eXAiOiJyYy13cnArand0IiwiYWxnIjoiRVMyNTYifQ.eyJzdWIiOiJ0ZXN0In0.c2lnbmF0dXJl-_";

    private readonly ECDsa _caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly X509Certificate2 _ca;
    private readonly X509Certificate2 _leaf;

    public RegistrationCertificateRequestBuilderTests()
    {
        var now = DateTimeOffset.UtcNow;

        var caRequest = new CertificateRequest("CN=Test Access CA", _caKey, HashAlgorithmName.SHA256);
        caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        caRequest.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        caRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(caRequest.PublicKey, false));
        _ca = caRequest.CreateSelfSigned(now.AddDays(-1), now.AddYears(1));

        var leafRequest = new CertificateRequest("CN=verifier.example", _leafKey, HashAlgorithmName.SHA256);
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafRequest.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        leafRequest.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(_ca, true, false));
        using var issued = leafRequest.Create(_ca, now.AddDays(-1), now.AddMonths(6), [1, 2, 3, 4]);
        _leaf = issued.CopyWithPrivateKey(_leafKey);
    }

    public void Dispose()
    {
        _leaf.Dispose();
        _ca.Dispose();
        _leafKey.Dispose();
        _caKey.Dispose();
    }

    private RegistrationCertificateRequestBuilder Builder() => new(
        [_leaf],
        RegistrationCertificate,
        new Uri("https://verifier.example/verify/jar"),
        TimeSpan.FromMinutes(5));

    private static PresentationRequestOptions Options(string clientId = "placeholder") => new()
    {
        ClientId = clientId,
        Nonce = "nonce-1",
        State = "state-1",
        DcqlQueryJson = Dcql.Mdoc("eu.europa.ec.eudi.pid.1", "eu.europa.ec.eudi.pid.1", "family_name"),
        ResponseUri = new Uri("https://verifier.example/verify/callback"),
    };

    private static JsonElement Part(string jws, int index) =>
        JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(jws.Split('.')[index])).RootElement.Clone();

    [Fact]
    public async Task BuildAsync_CarriesTheRegistrationCertificateInVerifierInfo()
    {
        using var builder = Builder();

        var request = await builder.BuildAsync(Options());

        var verifierInfo = Part(request.SignedRequestObject, 1).GetProperty("verifier_info");
        verifierInfo.ValueKind.Should().Be(JsonValueKind.Array);
        verifierInfo.GetArrayLength().Should().Be(1);
        verifierInfo[0].GetProperty("format").GetString().Should().Be("registration_cert");
        verifierInfo[0].GetProperty("data").GetString().Should().Be(
            RegistrationCertificate, because: "the wallet verifies a signature over these exact characters");
    }

    [Fact]
    public async Task BuildAsync_SignsVerifierInfoWithTheAccessCertificatesKey()
    {
        using var builder = Builder();

        var jws = (await builder.BuildAsync(Options())).SignedRequestObject;

        // The signature covers the payload that holds verifier_info, so a wallet that checks one
        // has checked the other. ES256 in JWS is the fixed-length r||s form SignData produces.
        var parts = jws.Split('.');
        using var publicKey = _leaf.GetECDsaPublicKey()!;
        publicKey.VerifyData(
                Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]),
                Base64UrlEncoder.DecodeBytes(parts[2]),
                HashAlgorithmName.SHA256)
            .Should().BeTrue();
        Part(jws, 1).TryGetProperty("verifier_info", out _).Should().BeTrue();
    }

    [Fact]
    public async Task BuildAsync_PinsTheRequestToTheAccessCertificatesClientId()
    {
        using var builder = Builder();

        var payload = Part((await builder.BuildAsync(Options("something else"))).SignedRequestObject, 1);

        builder.ClientId.Should().StartWith("x509_hash:");
        payload.GetProperty("client_id").GetString().Should().Be(
            builder.ClientId, because: "the wallet matches the client_id against the certificate in x5c");
    }

    [Fact]
    public async Task BuildAsync_LeavesTheHeaderToTheLibrary()
    {
        using var builder = Builder();

        var header = Part((await builder.BuildAsync(Options())).SignedRequestObject, 0);

        header.GetProperty("alg").GetString().Should().Be("ES256");
        header.GetProperty("x5c")[0].GetString().Should().Be(Convert.ToBase64String(_leaf.RawData));
    }

    [Fact]
    public async Task BuildAsync_RefusesOptionsThatAlreadyCarryVerifierInfo()
    {
        using var builder = Builder();
        var options = Options() with
        {
            VerifierInfoJson = """[{"format":"registration_cert","data":"x.y.z"}]""",
        };

        var act = () => builder.BuildAsync(options);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*verifier_info*");
    }

    [Fact]
    public void Constructor_RefusesAnEmptyRegistrationCertificate()
    {
        var act = () => new RegistrationCertificateRequestBuilder(
            [_leaf], "  ", new Uri("https://verifier.example/verify/jar"), TimeSpan.FromMinutes(5));

        act.Should().Throw<ArgumentException>().WithParameterName("registrationCertificate");
    }
}
