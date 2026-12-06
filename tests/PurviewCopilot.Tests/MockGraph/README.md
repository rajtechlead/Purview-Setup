# Local mock Graph endpoint

`MockGraphEndpoint` is an in-process loopback HTTP server for offline Graph work. It lets the
real `GraphTenantCollector` and `GraphAuthenticationProvisioner` run before a live tenant exists.

It starts on a free `127.0.0.1` port and implements the routes the product calls:

- `v1.0`: organization, domains, user/group/service-principal/site/team/device counts, directory
  roles and assignments, PIM eligibility, MFA registration, usage-report CSVs, subscribed SKUs,
  secure score, Defender incidents, Conditional Access policies on `beta`.
- Provisioning: `POST /applications`, `POST /servicePrincipals`, `addKey`, `addPassword`,
  `owners/$ref`, Graph service-principal role resolution and idempotent `appRoleAssignments`
  (admin consent).

Tests use it directly:

```csharp
await using var graph = MockGraphEndpoint.Start();
var collector = new GraphTenantCollector(tokens, http, graph.BaseUrl, graph.BetaUrl);
var snapshot = await collector.CollectAsync(auth);
```

`GraphSdkTenantCollector` exercises the same discovery facts through `GraphServiceClient` and typed
models; `GraphCollectorFactory` keeps REST as the default and selects the SDK path when
`PURVIEW_GRAPH_TRANSPORT=sdk`. `GraphTenantCollector`, `GraphAuthenticationProvisioner` and
`ConnectionVerifier` accept the
`IGraphTokenSource` seam and an optional Graph base URL; production call sites keep the
`CloudProfiles` defaults. `MockGraphEndpointTests` covers a full discovery read and a complete
provisioning run (application, certificate, owner, seven app roles and 14 consent assignments,
granted twice to prove idempotency).

The endpoint is test-only. It is never referenced by the product or by GitHub Actions.
