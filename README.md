# miEUDIverifier

[![NuGet](https://img.shields.io/nuget/v/miEUDIverifier.Core.svg)](https://www.nuget.org/packages/miEUDIverifier.Core/) [![NuGet downloads](https://img.shields.io/nuget/dt/miEUDIverifier.Core.svg)](https://www.nuget.org/packages/miEUDIverifier.Core/) [![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE) [![Docker on GHCR](https://img.shields.io/badge/GHCR-mibuw%2Fmieudiverifier-2496ED?logo=docker&logoColor=white)](https://github.com/Mibuw/miEUDIverifier/pkgs/container/mieudiverifier) [![Wallets](https://img.shields.io/badge/wallets-EU%20reference%20%7C%20EUDIWalletDE-003399)](#-works-with-two-wallet-ecosystems--live-and-testable)

**Reusable core library on NuGet:** `dotnet add package miEUDIverifier.Core` — a runnable
sample for the **German EUDI Wallet** that uses nothing but the package is in
[`samples/`](samples/README.md), together with where the endpoint, the certificates and the
wallet-facing response URL each belong.

A C#/.NET 8 **ASP.NET Core web app** (Minimal API with a browser UI) that reads identity data from
an EUDI Wallet over OpenID4VP. The German path verifies the presentation **in this process, with no
verifier backend**; the EU path talks to the **EUDI Verifier Backend REST API**. Why the two differ
is the first thing worth knowing about this repository, and it is explained below.

## ✅ Works with two wallet ecosystems — live and testable

Verified end-to-end on **4 November 2026** with a verifier backend on both paths, and again on
**11 November 2026** for the German path with no backend at all — a real presentation from the
German EUDI Wallet through this app, which is what
[mieudiverifier.mitterbucher.com](https://mieudiverifier.mitterbucher.com/?backend=de) has served
since. Last re-verified there on **30 November 2026**, on Tessio.Verifier 0.39.0 (package 2.2.0)
with a reissued Registration Certificate. Publicly testable examples of the German ecosystem are hard to come by, so both are open
here — code, deployment templates and the trust analysis behind them.

| Ecosystem | Wallet | Verifier identity | Verified by | Try it |
|-----------|--------|-------------------|-------------|--------|
| **EU reference** | EUDI Reference Wallet (iOS / Android) | eudiw.dev reference CA | the hosted backend at `verifier-backend.eudiw.dev` | [`/?backend=eu`](https://mieudiverifier.mitterbucher.com/?backend=eu) |
| **Germany 🇩🇪** | EUDIWalletDE (SPRIND closed beta) | German Relying-Party Access CA, RP Access Certificate via the [SPRIND sandbox](https://sandbox.eudi-wallet.org/) | **this application**, in process | [`/?backend=de`](https://mieudiverifier.mitterbucher.com/?backend=de) |

### Why one path needs no backend and the other does

A verifier backend exists to be the verifier: it holds the access certificate that signs the
request, and its identity is the one the wallet pins the request to. Where you hold that
certificate yourself, the backend is a container doing work your own process can do.

For Germany we hold it — the RP Access Certificate from the SPRIND sandbox — so the application
signs its own request objects, hosts the endpoints the wallet calls and verifies the presentation
with [Tessio.Verifier](https://github.com/tripledownab/tessio-verifier). One container instead of
two, and no JVM.

For the EU ecosystem we do not. There the verifier identity comes from the hosted backend at
`verifier-backend.eudiw.dev`, and no certificate of ours could replace it, so that path keeps its
HTTP client. `IVerifierEngine` is the seam between the two: three methods, two implementations, and
the UI, the polling and the session handling do not know which answered.

> **One thing the in-process path does not do: check revocation.** It confirms that the PID was
> validly issued, not that it is still valid, so a revoked PID is accepted. The page says so, in
> both languages. The cause is not a library defect — EAA-6.2.10.1-06.2 requires the status list's
> chain to be signed by whatever signed the Document Signer, and the German PID test issuer uses
> sibling CAs under one root, which that rule cannot describe. The full reasoning, and what was
> ruled out along the way, is in
> [`InProcessVerifierOptions.CheckRevocation`](src/miEUDIverifier.Core/Services/Tessio/InProcessVerifierOptions.cs).
> The EU path's backend does check it, which is one more reason that path keeps its client.

The German path requests the PID as `mso_mdoc` and asks for seven attributes: family name, given
name, date of birth, place of birth, nationality, issuing authority and issuing country — what its
Registration Certificate covers. The EU path sends the Wallet-RP Intended Use id `TEST-01`
(eudiw.dev has required a registration certificate since August 2026 — see
[Multiple trust ecosystems](#multiple-trust-ecosystems-backend)). The German path first completed on
28 July 2026, through a backend; the backend-free one on 11 November 2026, last re-verified on
30 November 2026.

Pick your ecosystem with the switcher above the QR code — each has its own QR code, because a
request object is signed by one access certificate and carries one `client_id`. The app ties the
ecosystems together through [named backends](#multiple-trust-ecosystems-backend).

What the German path requires beyond the EU one — and what it took to get there — is written up in
[docs/trust-and-multi-backend.md](docs/trust-and-multi-backend.md): the `x509_hash` client-id prefix,
an encrypted response (`direct_post.jwt`), a Registration Certificate for data minimisation, plus
the certificate pitfalls (AIA/CRL are signed extensions, and a reused key makes old and new
certificates share a Subject Key Identifier). All three failure modes surface in the wallet as the
same unhelpful `Could not trust certificate chain`.

---

This verifier reads **only the PID credential** (Personal Identification Data). Which attributes it
asks for is configuration, not code: `PidClaims` sets the default and `PidClaimsByBackend` overrides
it per backend. Attributes are given in **mso_mdoc spelling** and translated for SD-JWT VC, where
two of them differ.

Both formats are listed below because the EU path can receive either. The in-process German path
asks for `mso_mdoc` only, which is the format that wallet presents and that its Registration
Certificate covers.

The default is the three basic attributes. The German path (`de`) is configured for seven, which is
what its Registration Certificate covers:

| Attribute | mso_mdoc (`eu.europa.ec.eudi.pid.1`) | SD-JWT VC (`urn:eudi:pid:de:1`) | Default |
|-----------|--------------------------------------|----------------------------------|:-------:|
| Family name | `family_name` | `family_name` | ✅ |
| Given name | `given_name` | `given_name` | ✅ |
| Date of birth | `birth_date` | `birthdate` | ✅ |
| Place of birth | `place_of_birth` | `place_of_birth` | |
| Nationality | `nationality` | `nationalities` | |
| Issuing authority | `issuing_authority` | `issuing_authority` | |
| Issuing country | `issuing_country` | `issuing_country` | |

The extracted values land on `IdentityData`; anything returned beyond the mapped fields is kept in
`AdditionalClaims`.

> **Asking for more.** Add the attribute to `PidClaimsByBackend` — no rebuild needed. Two limits
> apply. A backend fronting a Registration Certificate may not request more than that certificate
> covers, or the wallet aborts; widening the request means a new certificate from the registrar.
> And the German PID does not carry every attribute the EU specification defines — the portrait,
> document number, sex, e-mail, phone number and expiry date are **not** included. Attributes
> without a mapped `IdentityData` field arrive in `AdditionalClaims`; to give one a typed field of
> its own, extend the mapping in
> [`VerifierApiService`](src/miEUDIverifier.Core/Services/VerifierApiService.cs).

## Flow (Cross-Device)

**Via a verifier backend** — the EU ecosystem. The wallet never talks to this app; it talks to the
backend, which is the verifier, and the app asks the backend what came in.

```
┌─────────────┐     POST /ui/presentations      ┌──────────────────────┐
│  Web app    │ ──────────────────────────────► │  EUDI Verifier       │
│  (Verifier) │ ◄────────────────────────────── │  Backend             │
│             │  transaction_id + request_uri   │  (verifier.eudiw.dev │
│  Show QR    │                                 │   or local)          │
│  code in    │                                 └──────────────────────┘
│  browser    │                                          ▲
│             │                                          │ VP Token
└─────────────┘                                          │
      ▲                                       ┌──────────┴───────┐
      │ GET /ui/presentations/{id}            │  EUDI Wallet App │
      │ (auto-polling)                        │  (iOS / Android) │
      │                                       │  scans QR code   │
      └───────────────────────────────────────┴──────────────────┘
```

**In process** — the German ecosystem. There is no second component: the wallet fetches the signed
request from this app and posts the presentation back to it, and the same process verifies it.

```
┌──────────────────────────────────────────────┐
│  Web app (the Verifier itself)               │
│                                              │
│  signs the request object with its own       │
│  access certificate, adds the registration   │
│  certificate as verifier_info                │
│                                              │
│  Show QR code ──────────────────────────────┐│
│                                             ││
│  GET  /verify/jar/{id}      the signed JAR  ││   ┌──────────────────┐
│  ◄──────────────────────────────────────────┼┼───│  EUDI Wallet App │
│                                             ││   │  (iOS / Android) │
│  POST /verify/callback      the encrypted   ││   │  scans QR code   │
│  ◄──────────────────────────────────────────┼┼───│                  │
│       response (direct_post.jwt)            ││   └──────────────────┘
│                                             ││
│  verifies it: issuer trust via x5c, device  ││
│  binding, digests, doctype                  ││
└─────────────────────────────────────────────┴┘
```

Either way the app starts a local web server, automatically opens the browser and shows the QR code
as an image. After the scan, the page polls for the result server-side and displays the identity
data – no manual reload needed.

One consequence of the in-process path worth expecting: after the wallet finishes, **a page opens
on the phone** and shows the verified attributes. It is deliberate on the library's side — a wallet
must not be able to tell a cross-device session from a same-device one by the shape of the answer,
so every processed response carries a `redirect_uri`. HAIP 1.0 §5.1 requires that member for the
same-device flow, OpenID4VP 1.0 §8.2 leaves it optional, and the reference backend sends nothing
there, which is why it is new rather than wrong.

What that page shows, what the surface behind it discloses and withholds, and the three things a
deployment can do about it — including serving your own page instead — are set out in
[the sample's README](samples/GermanPidTessioVerifier/README.md#a-page-opens-on-the-phone-afterwards).

## Try it (test endpoint)

A public test instance is available at **https://miEUDIverifier.mitterbucher.com** —
pick your ecosystem with the switcher above the QR code (or use the direct links
[above](#-works-with-two-wallet-ecosystems--live-and-testable)), then scan the QR code with your
EUDI Wallet App. **New request** gives you a fresh one.

> _No guarantee of availability_ — this endpoint may be offline at any time. To run your own
> instance, see the [Quick start](#quick-start) below.

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8)
- Internet access to `https://verifier-backend.eudiw.dev` **or** Docker (for local operation)
- EUDI Wallet App (Android / iOS) holding an issued PID credential – see the next section

## Set up the EUDI Wallet App & a test PID

For the verifier to read anything, the wallet app must be installed and must hold a
**PID credential** (Personal Identification Data). In the public demo environment this works
entirely with test data – no real ID document required.

### 1. Install the wallet app

- **Android:** Pre-built APKs are available as release assets:
  → [eudi-app-android-wallet-ui / releases](https://github.com/eu-digital-identity-wallet/eudi-app-android-wallet-ui/releases)
  Download the APK of the latest `*-Demo` version and sideload it
  ("Install from unknown sources" must be allowed). When switching versions a clean reinstall may
  be required (uninstall the previous version first).
- **iOS:** Source code and build instructions are at
  [eudi-app-ios-wallet-ui](https://github.com/eu-digital-identity-wallet/eudi-app-ios-wallet-ui)
  (no public App Store build – build it yourself or use a provided TestFlight invitation).

### 2. Load a test PID into the wallet

The public test environment [issuer.eudiw.dev](https://issuer.eudiw.dev/) issues PID credentials
with test data:

1. Open the **Credential Offer** page in your browser:
   [issuer.eudiw.dev/credential_offer](https://issuer.eudiw.dev/credential_offer)
2. Select **PID** in the **MSO Mdoc** format and generate the offer
   → a **QR code / barcode** (or a deep link) appears.
3. In the EUDI Wallet App go to **Documents** → **Add document / scan QR** and scan the barcode.
4. Follow the test environment's **authentication and confirmation steps** and accept the offer
   with **Add**.

Afterwards the PID credential is stored in the wallet and can be read by this verifier.

> **Note:** This verifier requests the PID in **both** formats — **mso_mdoc** and **SD-JWT VC**
> (`dc+sd-jwt`) — as alternative options, so the wallet can present whichever it holds. On the test
> issuer you can therefore load **PID (MSO Mdoc)** or **PID (SD-JWT VC)**; both work.
>
> In addition, the **German EUDI Wallet** (EUDIWalletDE, Bundesdruckerei prototype) is supported as
> a further option: its PID uses a different credential type
> (`https://demo.pid-issuer.bundesdruckerei.de/credentials/pid/1.0`) and the OIDC-style claim name
> `birthdate`, which this verifier requests as a separate DCQL alternative
> (configurable via `GermanPidVctValues`). Note that the wallet must also trust the verifier
> backend — with the public eudiw.dev demo backend this depends on the wallet's trust settings.

## Quick start

```bash
# 1. Clone the repository / unpack the project
cd miEUDIverifier

# 2. Restore dependencies and run
dotnet run --project src/miEUDIverifier
#    → The browser opens automatically (http://localhost:5050)

# 3. Scan the QR code in the browser with the EUDI Wallet App
#    → The app asks for consent to share the data
#    → After confirmation the web page shows name and date of birth
```

## REST API

Besides the demo page at `/`, the app exposes a **session-based REST API** so external
applications can run **any number of verifications in parallel**. Each `POST /api/verification`
creates an independent session with its own QR code, polling and result. The demo page is
unaffected.

| Method & path | Description |
|---------------|-------------|
| `POST /api/verification` | Start a verification. Returns `201` with `{ id, status, deepLink }`. |
| `GET /api/verification/{id}/qrcode` | QR code as a PNG image (`image/png`). |
| `GET /api/verification/{id}/status` | Current status: `waiting` / `complete` / `partial` / `error`. |
| `GET /api/verification/{id}/data` | Extracted PID data once available (`200`); `409` while still `waiting` or on `error`. |
| `DELETE /api/verification/{id}` | Discard the session and cancel its polling (`204`). |

Unknown session ids return `404`. Sessions are evicted automatically after
`SessionTtlMinutes` (default 30).

### Multiple trust ecosystems (`?backend=`)

A verifier backend signs every request object with **one** access certificate for **one** trust
ecosystem, so different wallets need different backend instances (see below). The app can serve
several from one deployment via **named backends**:

| Call | Behaviour |
|------|-----------|
| `GET /api/backends` | Lists the configured backend keys and the default. |
| `POST /api/verification?backend=<key>` | Starts the verification against that backend. Unknown/unconfigured key → `400`. |
| `POST /api/reset?backend=<key>` | Re-targets the current demo session to another backend. |
| `GET /?backend=<key>` | Demo page switches to that backend — also for an existing browser session. |

When more than one backend is configured, the demo page shows a **switcher** above the QR code with
one button per ecosystem, so testers do not have to type the query parameter. Switching starts a
fresh transaction and therefore a **new QR code**: a QR code is bound to one backend, because the
request object behind it is signed by that backend's access certificate and carries its `client_id`.
Scanning a QR code with the wrong wallet always fails — the German wallet only trusts the German
Registrar CA, the EUDI reference wallet only the eudiw.dev CA. There is no combined QR code for both.

With a single configured backend no switcher is rendered, so single-ecosystem deployments look
exactly as before.

The chosen backend is echoed back as `backend` in the status/data responses. Configure the
backends via environment (fluent with the `EUDI_` prefix):

```bash
EUDI_VerifierSettings__Backends__eu="https://verifier-backend.eudiw.dev"   # EUDI reference wallet
EUDI_VerifierSettings__Backends__de="http://eudi-verifier-backend-de:8080" # German EUDI Wallet (own backend)
EUDI_VerifierSettings__DefaultBackend="eu"
EUDI_VerifierSettings__IntendedUseIds__eu="TEST-01"   # required by eudiw.dev since Aug 2026 (see below)
EUDI_VerifierSettings__IntendedUseIds__de="pos-pid"   # references the backend's Registration Certificate
EUDI_VerifierSettings__ResponseModes__de="direct_post.jwt" # encrypted response (required by the German wallet)

# "de" runs against one Registration Certificate covering mso_mdoc AND dc+sd-jwt, so both are
# offered as either/or and "de" is NOT in MdocOnlyBackends. The generic EU SD-JWT option is
# dropped because that certificate does not cover it:
EUDI_VerifierSettings__SdJwtVctValuesByBackend__de__0=""
EUDI_VerifierSettings__GermanPidVctValuesByBackend__de__0="urn:eudi:pid:de:1"

# Attributes, in mso_mdoc spelling (SD-JWT gets birthdate / nationalities automatically):
EUDI_VerifierSettings__PidClaimsByBackend__de__0="family_name"
EUDI_VerifierSettings__PidClaimsByBackend__de__1="given_name"
EUDI_VerifierSettings__PidClaimsByBackend__de__2="birth_date"
EUDI_VerifierSettings__PidClaimsByBackend__de__3="place_of_birth"
EUDI_VerifierSettings__PidClaimsByBackend__de__4="nationality"
EUDI_VerifierSettings__PidClaimsByBackend__de__5="issuing_authority"
EUDI_VerifierSettings__PidClaimsByBackend__de__6="issuing_country"
```

When `Backends` is not set, the single `BackendUrl` is used as the `eu` backend (unchanged default).
A backend listed in `MdocOnlyBackends` requests **only** the `mso_mdoc` PID (no SD-JWT alternatives)
— required when its Registration Certificate is scoped to mso_mdoc; the demo page then shows a small
note so testers use the matching PID. `SdJwtOnlyBackends` is the mirror image, for a backend fronting
an SD-JWT VC certificate. `IntendedUseIds` maps a backend to a Wallet-RP Intended Use id sent as
`intended_use_id`, so the backend attaches the matching Registration Certificate.

> ### 🇩🇪 Ask the SPRIND registrar for **one** certificate covering **both** formats
>
> When configuring an intended use in the [SPRIND sandbox registrar](https://sandbox.eudi-wallet.org/),
> put **both** entries into the certificate's `credentials` array — `mso_mdoc` *and* `dc+sd-jwt`:
>
> ```json
> "credentials": [
>   { "format": "mso_mdoc",  "meta": { "doctype_value": "eu.europa.ec.eudi.pid.1" }, "claim": [ … ] },
>   { "format": "dc+sd-jwt", "meta": { "vct_values": ["urn:eudi:pid:de:1"] },        "claim": [ … ] }
> ]
> ```
>
> **Why it matters.** A transaction carries exactly one Registration Certificate: the verifier
> backend's `IntendedUse` holds a single `registrationCertificate` and builds the JAR as
> `listOf(verifierInfo)`. A request may not ask for more than that certificate covers, so **two
> separately issued certificates cannot be combined** — you would be back to one QR code per format.
> With one certificate covering both, a single request offers them via `credential_sets.options`
> as either/or, exactly as the German developer guide's reference PID request does, and the wallet
> answers with whichever PID it holds. That matters because a wallet may carry only one of the two.
>
> Note the spelling differs per format: `birth_date`/`nationality` in mso_mdoc become
> `birthdate`/`nationalities` in SD-JWT VC. `PidClaims` is given in mso_mdoc spelling and
> translated automatically.
>
> If you are stuck with single-format certificates, `MdocOnlyBackends` / `SdJwtOnlyBackends` scope a
> backend to one of them — a workaround, not the destination.

> **eudiw.dev requires a Registration Certificate (since August 2026).** Without an
> `intended_use_id` the reference backend now rejects every init request with
> `400 {"error":"MissingRegistrationCertificate"}`. You do **not** need to obtain a certificate of
> your own — a registration certificate is issued by a registrar, so a self-made one would not be
> trusted anyway. eudiw.dev publishes a public test intended use instead; list it with:
>
> ```bash
> curl https://verifier-backend.eudiw.dev/ui/intended-uses
> # → {"intended_uses":[{"intended_use_id":"TEST-01","description":"For Testing Purposes", …}]}
> ```
>
> Setting `IntendedUseIds__eu="TEST-01"` is enough to make the EU path work again. Its certificate
> covers `mso_mdoc`/`eu.europa.ec.eudi.pid.1` (claim `birth_date`) and `dc+sd-jwt`/`urn:eudi:pid:1`
> (claim `birthdate`), among others — so the PID request in this app fits it as-is. Mind that
> claim-name split if you extend the query: the mdoc PID says `birth_date`, the SD-JWT PID
> `birthdate`.

> **Why more than one backend?** The German EUDI Wallet (EUDIWalletDE) only trusts a verifier whose
> certificate comes from the German Relying-Party Access CA (obtained via the **SPRIND** sandbox),
> while the EUDI reference wallet trusts the eudiw.dev reference CA. One instance = one signing
> certificate = one ecosystem. The template for the German backend instance is in
> [`docker/docker-compose.de-backend.yml`](docker/docker-compose.de-backend.yml) — drop in the
> SPRIND-issued `.p12` and set `Backends__de`. Without that entry the app serves `eu` only and hides
> the switcher.
>
> **Status:** the public demo completes a presentation with **both** wallets — the EUDI reference
> wallet via `eu` and the German EUDI Wallet (SPRIND sandbox) via `de`. The German path was last
> re-verified on **30 November 2026**, in process, releasing all **seven** PID attributes as
> `mso_mdoc`. Through the backend it was last verified on **4 November 2026** against the d-you
> wallet, again with all seven attributes, in separate runs through `dc+sd-jwt` and `mso_mdoc`,
> which the request offers as alternatives for the wallet to choose from. That day also moved the
> default to `request_uri_method=get` and required the Registration Certificate to be reissued
> with one `claim` entry per attribute — a single entry listing several names grants only the
> first. The German path first completed on **28 July 2026**; the EU path was re-verified on
> **24 August 2026** after eudiw.dev began requiring a registration certificate, now sent as
> `IntendedUseIds__eu="TEST-01"`.
>
> Full background — trust model, why each wallet does or doesn't work, the SPRIND onboarding path
> and the multi-backend design — is documented in
> [docs/trust-and-multi-backend.md](docs/trust-and-multi-backend.md); what the registration
> certificate must look like for the wallet to release attributes is in
> [docs/german-pid-presentation.md](docs/german-pid-presentation.md).

### Example

```bash
BASE=http://localhost:5050

# 1. Start a verification → returns a session id
ID=$(curl -s -X POST $BASE/api/verification | jq -r .id)

# 2. Show the QR code to the user (PNG) — or render the returned deepLink yourself
curl -s $BASE/api/verification/$ID/qrcode -o qr.png

# 3. Poll the status until it is "complete"
curl -s $BASE/api/verification/$ID/status
#    {"id":"…","status":"waiting","error":null}

# 4. Fetch the PID data once complete
curl -s $BASE/api/verification/$ID/data
#    {"id":"…","status":"complete","familyName":"…","givenName":"…",
#     "birthDate":"1967-06-10","format":"mso_mdoc"}

# 5. Clean up (optional — otherwise the session expires after the TTL)
curl -s -X DELETE $BASE/api/verification/$ID
```

## Configuration

All settings live under `VerifierSettings` in `src/miEUDIverifier/appsettings.json`. Nothing below
is hardcoded — every key can be overridden without touching the code, so the app can be pointed at
your own backend and your own trust ecosystem.

**Backend & ecosystems**

| Key | Default | Description |
|-----|---------|-------------|
| `BackendUrl` | `https://verifier-backend.eudiw.dev` | URL of the verifier backend, i.e. the REST API — **not** `verifier.eudiw.dev`, which serves the demo UI (used when `Backends` is empty) |
| `Backends` | *(empty)* | Named backends, key → base URL. Enables `?backend=<key>` and the UI switcher |
| `DefaultBackend` | `eu` | Backend used when no `?backend=` is given |
| `MdocOnlyBackends` | *(empty)* | Backend keys that request only the `mso_mdoc` PID (no SD-JWT alternatives) |
| `IntendedUseId` | `TEST-01` | Fallback `intended_use_id` for backends with no `IntendedUseIds` entry. eudiw.dev requires one since August 2026; `TEST-01` is its public test entry |
| `IntendedUseIds` | *(empty)* | Backend key → `intended_use_id` (selects the backend's Registration Certificate); overrides `IntendedUseId` |
| `ResponseModes` | *(empty)* | Backend key → `direct_post` or `direct_post.jwt` (per-ecosystem override) |

**Protocol**

| Key | Default | Description |
|-----|---------|-------------|
| `Profile` | `openid4vp` | OpenID4VP profile (`openid4vp` or `haip`) |
| `JarMode` | `by_reference` | How the request JWT is passed (`by_reference` / `by_value`) |
| `RequestUriMethod` | `post` | HTTP method for `request_uri` (`post` / `get`) |
| `ResponseMode` | `direct_post` | Default wallet response mode (`direct_post` / `direct_post.jwt`) |
| `AuthorizationRequestScheme` | `openid4vp` | URI scheme for the QR deep link (e.g. `eudi-openid4vp`, `haip-vp`) |

> **Wallet aborts with “HAIP profile requires an encrypted response mode (direct_post.jwt or
> dc_api.jwt)”?** That check runs inside the wallet, before the consent screen, so nothing reaches
> your logs. A wallet enforcing the HAIP profile refuses an unencrypted `direct_post`. Set
> `ResponseMode` (or the per-backend `ResponseModes__<key>`) to `direct_post.jwt` — the backend then
> advertises an ephemeral ECDH-ES P-256 key in `client_metadata` and decrypts the JWE response. Both
> the EUDI reference backend and a self-hosted instance support it, so `direct_post.jwt` is the safer
> choice for any wallet whose profile you do not control.

**Credentials accepted**

| Key | Default | Description |
|-----|---------|-------------|
| `SdJwtFormat` | `dc+sd-jwt` | DCQL format id for SD-JWT VC (older stacks used `vc+sd-jwt`) |
| `PidClaims` | name + birth date | PID attributes to request, in mso_mdoc spelling (`birth_date`/`nationality` become `birthdate`/`nationalities` for SD-JWT) |
| `PidClaimsByBackend` | — | Per-backend override of `PidClaims` |
| `SdJwtVctValues` | ARF + spec example | Accepted `vct` values for the SD-JWT VC PID |
| `SdJwtVctValuesByBackend` | — | Per-backend override of `SdJwtVctValues`; a blank entry drops the option |
| `GermanPidVctValues` | `urn:eudi:pid:de:1` + Bundesdruckerei prototype | Accepted `vct` values for the German PID; empty list disables that DCQL option |
| `GermanPidVctValuesByBackend` | — | Per-backend override of `GermanPidVctValues`; a blank entry drops the option |
| `IssuerChain` | EUDI demo CA | PEM certificate chain of the trusted PID issuer |

**Runtime**

| Key | Default | Description |
|-----|---------|-------------|
| `PollIntervalSeconds` | `3` | Polling interval (seconds) |
| `PollTimeoutSeconds` | `120` | Maximum wait time for the wallet response |
| `SessionTtlMinutes` | `30` | Time-to-live for verification sessions (REST API and browser) |

Override via environment variable (prefix `EUDI_`, `__` separates the levels):
```bash
EUDI_VerifierSettings__BackendUrl=http://localhost:8080 dotnet run --project src/miEUDIverifier
```

Or via CLI argument:
```bash
dotnet run --project src/miEUDIverifier -- --VerifierSettings:BackendUrl=http://localhost:8080
```

### Where the verifier's identity lives

Whatever signs the request objects *is* the verifier, and that is what decides where its identity
is configured. The two paths differ here, and nowhere else that matters.

**The in-process path (German ecosystem).** The identity is this application's, so it is configured
here, under `VerifierSettings:InProcess`:

| Setting | Purpose |
|---------|---------|
| `InProcessBackend` | Which named ecosystem is verified in process (`de`) |
| `InProcess:PublicBaseUrl` | The wallet-facing base URL. Not localhost: the wallet fetches the request object and posts the response over the internet |
| `InProcess:AccessCertificatePath` *(+ `AccessCertificatePassword`)* | The PKCS#12 with the private key, the RP access certificate **and its issuing CA** |
| `InProcess:RegistrationCertificate` *(or `…Path`)* | The registration certificate, verbatim — the wallet verifies a signature over those exact bytes |
| `InProcess:IssuerTrustAnchorDirectory` | The PID issuer's CA certificates. Without them a presentation verifies cryptographically and is still refused as untrusted |
| `InProcess:RequestedClaims` | What to ask for. Must stay within what the registration certificate grants, or the wallet drops the request with no consent screen |
| `InProcess:CheckRevocation` | Off, and [for a documented reason](src/miEUDIverifier.Core/Services/Tessio/InProcessVerifierOptions.cs) |

The chain matters, not just the leaf: HAIP 1.0 §5 and ETSI TS 119 472-2 §6.4.2 want the access
certificate **and its path up to, but excluding, the trust anchor** in the JAR's `x5c`. A PKCS#12
holding only the leaf produces a request a wallet may refuse to build a path for. The trust anchors
for the German test issuer can be fetched with
[`samples/GermanPidTessioVerifier/fetch-trust-anchors.sh`](samples/GermanPidTessioVerifier/fetch-trust-anchors.sh).

**The HTTP path (EU ecosystem).** The identity belongs to the verifier backend, because that is
what signs there. Configure it via `VERIFIER_*` environment variables — a fully commented template
is in [`docker/docker-compose.de-backend.yml`](docker/docker-compose.de-backend.yml), which is also
how the German path was run until 11 November 2026 and remains a working alternative:

| Backend setting | Purpose |
|-----------------|---------|
| `VERIFIER_PUBLICURL` | Wallet-facing base URL; must match the access certificate's SAN |
| `VERIFIER_ACCESS_CERTIFICATE_KEYSTORE` *(+ `_TYPE`, `_PASSWORD`, `_ALIAS`, `_SIGNING_ALGORITHM`)* | The PKCS#12 with your private key and RP access certificate |
| `VERIFIER_CLIENTIDPREFIX` / `VERIFIER_ORIGINALCLIENTID` | Client-id scheme (`x509_san_dns`, `x509_hash`, …) and its value |
| `VERIFIER_INTENDEDUSES_<n>_ID` / `_REGISTRATIONCERTIFICATE` | Registration Certificates, referenced from `IntendedUseIds` above |
| `VERIFIER_ATTESTATIONCLASSIFICATIONS` | Which attestation types the backend accepts |

Certificates are therefore fully parameterised — they are simply mounted into the backend rather
than configured in this app. To reuse this project in another ecosystem you need your own access
certificate from that ecosystem's registrar; nothing in the code is bound to a specific issuer.

**The one deliberate limit:** this is a PID verifier by design. The requested credential is the
**PID**, and asking for a different credential type means editing the DCQL query — in
[`VerifierApiService`](src/miEUDIverifier.Core/Services/VerifierApiService.cs) for the HTTP path,
or in [`TessioVerifierEngine`](src/miEUDIverifier.Core/Services/Tessio/TessioVerifierEngine.cs) for
the in-process one, where the doctype and namespace come from `InProcess:DocType` and
`InProcess:MdocNamespace` and the query is built by the library's public `Dcql` helper. Which
*claims* are requested is configuration on both paths. Making the whole DCQL query configurable
would be a welcome PR.

## Hostname, IP address & HTTPS/SSL

The address and port the built-in web server (Kestrel) listens on are controlled via the
`Kestrel:Endpoints` section in `src/miEUDIverifier/appsettings.json`. By default only **HTTP** is
active:

```jsonc
{
  "Kestrel": {
    "Endpoints": {
      "Http": {
        "Url": "http://0.0.0.0:5050"
      }
    }
  }
}
```

### Hostname / IP address / port

The `Url` value determines the binding and port. On startup the detected local and LAN addresses
are printed to the console.

| Example `Url` | Meaning |
|---------------|---------|
| `http://0.0.0.0:5050` | All network interfaces (also reachable on the LAN) – default |
| `http://localhost:5050` | Local machine only |
| `http://192.168.1.42:5050` | Bind to a specific **IP address** |
| `http://my-hostname:5050` | Bind to a specific **hostname** |

### Enable HTTPS / SSL

Add an `Https` endpoint with a certificate. Kestrel supports two certificate formats:

**A) PFX/PKCS#12 (certificate + key in a single file):**
```jsonc
"Kestrel": {
  "Endpoints": {
    "Http":  { "Url": "http://0.0.0.0:5050" },
    "Https": {
      "Url": "https://0.0.0.0:5443",
      "Certificate": {
        "Path": "certs/my-certificate.pfx",
        "Password": "<do-not-put-it-here-see-below>"
      }
    }
  }
}
```

**B) PEM (separate certificate and key files):**
```jsonc
"Https": {
  "Url": "https://0.0.0.0:5443",
  "Certificate": {
    "Path": "certs/fullchain.pem",
    "KeyPath": "certs/privkey.pem"
  }
}
```

If an HTTPS endpoint is configured, the app automatically opens the local HTTPS address
(`https://localhost:<port>`) on startup.

### Do NOT store the certificate password in clear text

The password does **not** belong in the committed `appsettings.json`. Instead:

```bash
# Via environment variable (prefix EUDI_, __ separates the levels):
EUDI_Kestrel__Endpoints__Https__Certificate__Password=secret dotnet run --project src/miEUDIverifier

# Or via user secrets (local only, never written to the repo):
dotnet user-secrets --project src/miEUDIverifier set "Kestrel:Endpoints:Https:Certificate:Password" "secret"
```

> **Note:** `*.pfx`, `*.pem`, `*.key`, `*.crt` as well as the `Cert/` folder are already excluded
> in `.gitignore`/`.dockerignore` – so certificates won't accidentally end up in the repository or
> Docker image.

### Create a development certificate (optional)

For local HTTPS without your own certificate:
```bash
dotnet dev-certs https -ep certs/dev.pfx -p devpass
dotnet dev-certs https --trust          # mark the certificate as trusted in the OS
```

### Docker

Mount the certificate into the container as a volume, publish the port and pass the password as an
environment variable – never copy it into the image:
```bash
docker run --rm \
  -p 5443:5443 \
  -v "$PWD/certs:/app/certs:ro" \
  -e EUDI_Kestrel__Endpoints__Https__Url="https://0.0.0.0:5443" \
  -e EUDI_Kestrel__Endpoints__Https__Certificate__Path="certs/my-certificate.pfx" \
  -e EUDI_Kestrel__Endpoints__Https__Certificate__Password="secret" \
  mieudiverifier:latest
```

## Local verifier backend (Docker)

For development without internet access or for full control:

```bash
cd docker
docker compose up -d

# Then start the app pointing at the local URL:
EUDI_VerifierSettings__BackendUrl=http://localhost:8080 dotnet run --project src/miEUDIverifier
```

> **Note:** With a local backend the wallet app must be able to reach the backend.
> Replace `localhost` with your machine's LAN IP and set `VERIFIER_PUBLICURL` in
> `docker/docker-compose.yml` accordingly.

## Project structure

```
miEUDIverifier/
├── miEUDIverifier.sln
├── README.md
├── Dockerfile                              # Container build of the web app
├── docker/
│   └── docker-compose.yml                  # Local EUDI verifier backend stack + app
├── samples/
│   ├── README.md                            # Endpoint, certificates, response URL
│   ├── GermanPidVerifier/                   # ASP.NET Core app, NuGet package only
│   └── GermanPidTessioVerifier/             # The same package, no verifier backend
└── src/
    ├── miEUDIverifier/                      # ASP.NET Core web app (Minimal API)
    │   ├── miEUDIverifier.csproj
    │   ├── appsettings.json                # Config: backend, Kestrel/HTTPS, logging
    │   ├── Program.cs                       # Entry point, endpoints & flow control
    │   └── WebServer/
    │       ├── AppState.cs                  # Runtime state (transaction, polling)
    │       └── HtmlPage.cs                  # Single-page browser UI (HTML)
    ├── miEUDIverifier.Core/                 # Reusable library
    │   ├── miEUDIverifier.Core.csproj
    │   ├── MiEUDIverifierExtensions.cs      # AddMiEUDIverifier() DI extension
    │   ├── Configuration/
    │   │   └── VerifierSettings.cs          # Configuration model
    │   ├── Models/
    │   │   ├── InitTransactionRequest.cs    # DCQL request
    │   │   ├── InitTransactionResponse.cs   # Response with transaction_id
    │   │   └── WalletResponseModels.cs      # VP response & IdentityData
    │   └── Services/
    │       ├── IVerifierEngine.cs           # The seam: one contract, two engines
    │       ├── VerifierApiService.cs        # Engine 1: verifier backend over HTTP
    │       ├── QrCodeService.cs             # QR code output (PNG)
    │       └── Tessio/                      # Engine 2: in process, no backend
    │           ├── TessioVerifierEngine.cs          # Sessions, requests, responses
    │           ├── TessioVerifierExtensions.cs      # DI + the wallet-facing endpoints
    │           ├── InProcessVerifierOptions.cs      # What a deployment must supply
    │           ├── RegistrationCertificateRequestBuilder.cs  # Adds verifier_info
    │           ├── AccessCertificateChain.cs        # Leaf + path, anchor excluded
    │           └── HostedRequestObjects.cs          # Serves the signed JARs
    └── miEUDIverifier.Core.Tests/           # xUnit tests (offline)
```

## Standards & protocols used

| Standard | Description |
|----------|-------------|
| [OpenID4VP 1.0](https://openid.net/specs/openid-4-verifiable-presentations-1_0-final.html) | Presentation protocol |
| [DCQL](https://openid.net/specs/openid-4-verifiable-presentations-1_0.html#name-digital-credentials-query-l) | Digital Credentials Query Language |
| [ISO/IEC 18013-5](https://www.iso.org/standard/69084.html) | mDL / mDoc data format |
| [SD-JWT VC](https://datatracker.ietf.org/doc/draft-ietf-oauth-sd-jwt-vc/) | Selective Disclosure JWT Verifiable Credentials |
| [EUDI ARF](https://github.com/eu-digital-identity-wallet/eudi-doc-architecture-and-reference-framework) | EU Digital Identity Architecture |

## Referenced EUDI repositories

- [eudi-srv-verifier-endpoint](https://github.com/eu-digital-identity-wallet/eudi-srv-verifier-endpoint) – Verifier backend (Kotlin/Spring Boot)
- [eudi-web-verifier](https://github.com/eu-digital-identity-wallet/eudi-web-verifier) – Verifier frontend
- [eudi-app-android-wallet-ui](https://github.com/eu-digital-identity-wallet/eudi-app-android-wallet-ui) – Android wallet app
- [eudi-app-ios-wallet-ui](https://github.com/eu-digital-identity-wallet/eudi-app-ios-wallet-ui) – iOS wallet app
- [eudi-srv-pid-issuer](https://github.com/eu-digital-identity-wallet/eudi-srv-pid-issuer) – PID issuer

## License

Licensed under the **Apache License, Version 2.0** – in line with the EUDI Reference
Implementation. See [LICENSE](LICENSE) and [NOTICE](NOTICE).

Copyright 2026 Wolfgang Mitterbucher.

All third-party dependencies are permissive (MIT / Apache 2.0) and compatible with this license.

---

## Author

**Wolfgang Mitterbucher** — Software Engineering & Digital Identity, Leonding (Austria)

🌐 [www.mitterbucher.com](https://www.mitterbucher.com) · 💼 [LinkedIn](https://at.linkedin.com/in/wolfgangmitterbucher) · ✉️ office@mitterbucher.com

**More open-source projects:** [miPDFconvert](https://github.com/Mibuw/miPDFconvert) · [miPDFvalidator](https://github.com/Mibuw/miPDFvalidator) · [miEUDIverifier](https://github.com/Mibuw/miEUDIverifier)
