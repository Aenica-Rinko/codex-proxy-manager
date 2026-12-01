# Architecture

Codex Proxy Manager is a Windows multi-application proxy manager. It owns the
local core lifecycle and routing policy, delegates proxy protocols to Mihomo,
and launches clients only on an explicit request.

## Current components

- `LocalFileImport`: bounded strict text snapshot, source path not persisted, node-only parsing through an isolated Mihomo file provider with no target/data listeners, health checks or inherited CLASH hooks; private snapshot/scoped config and rollback of exact newly created files. Full original global policy and remote providers are not imported.

- `DashboardForm`: connection state, traffic, latency, and node switching UI.
- Dashboard polling runs on one background worker at a time, with copied controller credentials and revision checks before UI updates; stopped/switched sessions discard stale results. Health-check results also require the original session/node. "Entry available" is not an end-to-end login claim.
- `LocalControllerTransport`: shared loopback-only GET/PUT/DELETE transport; no inherited proxy or redirects, response cap, connection/read timeout and total wall-clock abort deadline.
- `UiTheme` / `UiCardPanel` / `UiButton` / `UiComboBox`: unified semantic dark/light design token palette (`ThemePalette`), Bento-style rounded containers, and native keyboard/accessibility controls shared across the dashboard and all modal dialogs.
- `SessionCoordinator` / `TrafficMeter`: explicit core lifecycle, including `CleanupPending`; single-flight operation gating, revision invalidation, and cumulative-to-rate traffic sampling.
- `ApplicationProcesses` / `ApplicationProcessesForm`: read-only exact-path process scanning and user-confirmed snapshot termination with PID + start-time + full-path re-verification and self/core protection.
- `PrivacyCenterForm`: live configuration/request state, screenshot masking, bounded log actions, explicit local browser behavior test.
- `PrivacyLog`: fixed event output only, size/age rotation, exact non-recursive log cleanup.
- `BrowserPrivacyProbe`: Chrome/Edge-only temporary profiles, loopback HTTP/STUN fixtures, bounded local CDP requests; never attach to the user's current browser or claim global leak protection.
- `ManagerContext`: UI/tray orchestration, user actions and revision-checked presentation; no core Process ownership, YAML session preparation or node REST implementation.
- `ProxySessionService`: owns the core, explicit launch requests, private configuration snapshot, and recovery journal. Core startup does not depend on any client process. Loss of the core prompts cleanup; application exit does not.
- `SystemProxyLease` / `ISystemProxyAdapter`: journaled handover of the three Windows manual proxy/PAC values, with an in-memory adapter for unit tests.
- `RecoveryWatchdog`: shares the locked recovery pathway and validates the session token and core identity. A failed restore leaves the journal for the next manager.
- `ControllerClient` / `IControllerClient`: immutable loopback endpoint/secret pair and injectable read/write boundary over the existing bounded transport.
- `NodeControlService` / `NodeHealthPolicy`: catalog parsing, selector policy, copied delay snapshots, split core/node operations and per-node consecutive failure tracking. A missing explicitly configured selector is an error, not permission to control another group.
- `DashboardPoller`: single-flight background collection with no Form/control references; the UI adapter still checks revisions before displaying results.
- `ProcessProxyLauncher`: installed MSIX package discovery and direct executable launch with Electron proxy flags plus child-only proxy environment variables.
- `RunningApplication`: bounded read-only Chromium argument inspection or native exact-executable validation. Already-running apps are not replaced. Raw process command lines stay in memory and are never logged or saved; environment-mode configuration cannot be verified from a running process.
- `PrivacyProtection`: per-app optional launch restrictions for WebRTC, browser host resolution and QUIC. Requests are not enforcement guarantees; Electron may ignore WebRTC switches. No global policies or firewall rules are written.
- `ApplicationConfiguration`: backward-compatible app enablement, executable validation, merged process scope, and an independent system-proxy routing template.
- `ApplicationManagerForm`: app onboarding, edit, removal, and selection UI.
- `UiTheme` / `UiChrome`: native DWM theme with legacy fallback, shared fonts, owned vector icon handles, themed lists and public-only shell notifications. Dashboard gestures use the same node identity and operation guards as the regular buttons.
- `Diagnostics`: read-only state collection, process-filtered connection counts, bounded local API reads, and allowlisted report messages.
- `DiagnosticsForm`: asynchronous checks, opt-in node probe, and local export of the displayed report.
- `NodeCatalog` / `NodePreferences`: display-only search/sort and atomic per-profile favorite storage.
- `StartupConfiguration`: per-user settings and active-profile resolution.
- `MihomoConfigFactory`: safe process-scoped configurations for local upstreams.
- `ProfileManagerForm`: multi-profile selection and source onboarding.
- `ProviderConfigFactory`: HTTP subscriptions and file-backed URI/Base64 providers.
- `ManagerContext` automation: provider refresh, group delay ranking, current-node health checks, and failover after three consecutive failures.
- Split controller plane: traffic statistics and connection resets stay on the managed core, while node operations may target a user-selected local Mihomo-compatible API.
- Bundled core: an unmodified Mihomo executable controlled through its local API.

All private profiles, logs, runtime state, and mutable core data live under:

```text
%LOCALAPPDATA%\CodexProxyManager
```

The source directory contains only templates and immutable application assets.

## v2.1 core and routing

One local core shares a single current profile across all enabled clients. Legacy
settings without an enablement list select the old active application, and its
effective profile becomes the global profile. Migration is read-only until a
configuration change is saved. Known process rules are generated into a private
YAML snapshot; the original nodes, groups and provider configuration are not
rewritten. The session copy refuses additional listeners and enabled TUN/DNS.

- **Application isolation (default):** guard Mihomo and the manager, preserve
  local/CN bypasses, merge enabled-app scopes, and terminate with `MATCH,DIRECT`.
  Custom main processes match executable name plus exact full path. Opt-in
  directory scopes authorize the tree, not a parent PID. No Windows proxy or
  global environment setting is changed for this mode.
- **System proxy (explicit opt-in):** use the same loopback listener and protect
  the core/manager, route CN direct, and apply the profile's selected policy to
  remaining system-proxy traffic. No TUN, WinHTTP or automatic proxy discovery
  is managed. The enablement list restricts launch requests, not system traffic.

Only after an authenticated controller and local data listener are ready does the
system-proxy mode journal the previous `ProxyEnable`, `ProxyServer`, and
`AutoConfigURL` and write the temporary settings. A named per-journal mutex
serializes the manager and watchdog. Rollback checks current ownership, leaves
external changes intact, and restores the endpoint last so interrupted writes
are retryable. If the registry is restored but the WinINet refresh fails, a
persisted marker lets the next retry refresh without rewriting the values.
`CleanupPending` blocks starts and changes until cleanup succeeds. Legacy
emergency scripts refuse to modify these newer journals.

Client launches and core starts are separate actions. Chromium gets process-local
flags and environment, environment mode gets only child variables, and native
clients must configure their own SOCKS5/HTTP endpoint. Neither a running process
nor a ready listener proves the app is using the proxy.

## v0.8 diagnostics boundary

The dashboard captures an input snapshot for diagnostics. The separate
`--diagnostics` entry point reads saved settings/state without launching a session,
acquiring the manager mutex, or persisting settings. Private input fields (paths,
controller secrets and group names) are never serialized into reports.

Default checks are local-only: required files, target process, session state,
Windows manual proxy/PAC settings, the mixed port, core authentication, node
selection, and target-process connection counts. A missing target connection is
inconclusive; the report does not equate it with failure. Registry inspection does
not cover TUN, VPN, or automatic proxy discovery. No check repairs settings,
switches nodes, starts applications, or changes the core lifecycle.

Controller requests accept only normalized loopback URLs, disable redirects and
HTTP proxy inheritance, and limit response size. API connection/read timeouts are
3.5 seconds (7 seconds for the optional probe); the local TCP check waits up to
600 ms. Cancellation is checked between operations. The node probe is off by
default and explicitly requests gstatic's generate_204 endpoint through the
selected node; its success does not establish application login availability.

Reports use fixed messages and numeric counts/delays, never raw exception text,
API bodies, connection destinations, node identities, credentials, or logs.
Export writes the completed on-screen snapshot as UTF-8 text to a user-selected
file. There is no upload or automatic clipboard copy. Isolated tests cover live
APIs, bad authentication, occupied stopped-session ports, default probe omission,
process filtering, privacy fixtures, and timeout handling.

## v0.9 node catalog boundary

The dashboard owns a copied node snapshot. Search (name/protocol), sorting and
favorite filtering operate on that copy only; ManagerContext retains its complete
node list for latency tests, automatic selection and failover. Row tags always
carry exact node names. Sorting preserves selection by identity; filtering a
selection out clears it so a hidden row cannot be switched accidentally. The
visible/total count and hidden-current warning make filtering explicit.

Favorites are stored separately in per-user `node-preferences.json`, keyed by
profile ID and exact, case-sensitive node name. Profile names may change without
losing favorites. Temporarily missing nodes retain their entries; renamed nodes
need to be favorited again. Profile changes clear the previous view and filters.
Writes reread the file, update one profile, then atomically replace the file.
Malformed data is not silently overwritten. The single manager owns normal
writes; concurrent manual editing is not supported. This file contains private
node names and is excluded from diagnostics and source control.

`--preview` has memory-only favorites and no proxy lifecycle. Tests exercise pure
filter/sort behavior, native ListView selection identity, filter reset, persistence,
profile isolation and corrupt-file preservation alongside network regressions.

## v0.10 onboarding and release boundary

AppInfo.Version is the sole numeric version source. The EXE filename is fixed;
build scripts parse the version for package metadata; assembly attributes and UI/report
titles use it directly. build-common.ps1 owns the production source-file list.

InstallationCheck reads required nonempty files, accepting cached per-user
geodata. It does not execute or authenticate the core. First-run and missing-file
paths show GettingStartedForm before creating user directories or opening profile
configuration. Closing the guide leaves settings untouched. New profile defaults
disable auto-start; existing saved preferences are preserved. --guide is read-only
and bypasses normal session startup and the manager mutex.

package.ps1 compiles into a unique temporary directory and copies only explicit
release inputs, excluding all runtime and user data. It includes a file-hash
manifest and writes a separate ZIP hash, refusing an existing destination.
test-package.ps1 builds an isolated fixture containing forbidden canary files and
verifies exact archive entries, hashes, version and overwrite refusal. These
checks do not prove that allowed source/doc contents are free of private data.
UnitOnly tests omit installed-Codex and core-dependent integration; the complete
test mode retains those checks. Earlier releases have passed hosted CI; a new
local revision is not validated there until its own run passes. The project's original source is GPL-3.0-only,
attributed to Rinko; third-party licenses remain separate. Public distribution
remains gated by RELEASE_CHECKLIST.md; v2.1.0 is an unsigned manager-only package.

## v2.0 WebView2 shell

`IManagerShell` connects the legacy WinForms and the WebView2 renderer to the
same `ManagerContext`, workers, tray, and session coordinator. The latter is
still the authority for cleanup, readiness, and session transition rules.
`ProfileService` owns profile draft validation, topology staging, persistence,
and loopback probes for both UIs. There is no loopback web server for the UI.

The shell intercepts resources for its embedded HTTPS origin and fails closed
for unlisted paths, other origins, frames, popups, and downloads. Resource
names are whitelisted in the compiler and package scripts; a strict CSP
blocks inline script and direct connections. `WebUiBridge` admits only typed,
explicit RPC routes and keeps raw service DTOs and errors out of events.
Opaque node IDs and one-use reviewed process tokens are resolved in C#.
Native dialogs mediate all renderer-requested file choices and process
termination. `UiPreferencesStore` and the WebView2 cache use safe paths in
the user data root; the preview uses its own ephemeral directory instead.

## v0.10.1 acceptance fix

The profile editor's external-controller check previously used synchronous
WebClient calls on the UI thread. It now captures address/secret before awaiting
a worker task and reuses Diagnostics.ReadApi's loopback-only, no-proxy,
no-redirect transport with 2.5-second request/read timeouts. The trigger is
disabled while pending; completion avoids disposed controls. Results include
only a selector count or fixed error categories, not raw server text. Closing
the form does not abort an in-flight socket; it completes or times out in the
background. Since v0.11.2 each request also has an abort deadline for slow-drip bodies.

ControllerProbeTests use local fixture servers for authentication, invalid JSON
structure, redirects and slow responses. A hidden native form plus timer/message
pump verifies the handler returns promptly and that the UI continues processing
events until completion, without saving configuration. These are local tests,
not a substitute for clean-OS or real external-client acceptance.

## v0.11.2 recovery and persistence hardening

Session state is size-bounded and atomically replaced. New states identify the
session token and exact core executable/start time; the watchdog requires the
original token and never kills a core solely by PID/name. Unverifiable legacy
process identities are not killed by the watchdog. Scoped orphan cleanup checks
an exact `-f` argument, executable and WMI creation time (microsecond precision).
Recovery tooling also rechecks executable/creation time before stopping a process.
All recorded paths/state stay in private user data, never diagnostic exports.

Settings and favorites reject linked paths and oversized input. User config paths
must be relative, contained in the data root, without alternate streams or linked
parents. Duplicate/null profile identifiers fail with the original file retained.
Controller URLs accept IPv4/IPv6 loopback or localhost, not URL credentials,
non-root paths, query strings or fragments. These are local integrity checks,
not encryption or protection against an attacker running as the same user.

## Planned backend adapters

v1.1.0 local YAML import uses ImportedTopology (YamlDotNet representation model,
bounded parse/alias expansion, closed references including dialer-proxy). Only
nodes/groups cross into manager-owned config; validation runs the core in test
mode with no listeners or health checks. URI/Base64 retains the isolated provider
path. StrategyGraph resolves nested selectors for manager failover; automatic
groups stay core-owned. The strategy window changes explicit selector members,
never rewrites the import graph or mutates system settings. DLL inputs are pinned
by SHA-256 in both build and publication safety checks.

Since v0.11.3 lifecycle, node policy and polling have separate service boundaries,
and unit tests inject IControllerClient fixtures rather than reflecting into
ManagerContext's process fields. This prepares for adapters but does not implement
sing-box, multi-session operation or transparent interception. The core remains
Mihomo-specific, and the selected application still needs launch proxy support.

Each backend should eventually implement start, stop, health, traffic, node list,
latency test, and node switch operations. Planned adapters are:

1. Bundled Mihomo with HTTP subscriptions, URI/Base64 providers, or managed nodes.
2. Local HTTP/SOCKS5 upstream exposed by another proxy application.
3. External Mihomo-compatible REST API (implemented in v0.5 for loopback controllers).
4. sing-box after its API and configuration behavior are isolated in an adapter.

Protocol encryption and transport implementations do not belong in this project.
They remain the responsibility of the selected proxy core.
