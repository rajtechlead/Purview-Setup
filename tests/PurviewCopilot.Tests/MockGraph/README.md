# Local mock Graph transport

`MockGraph` is an in-process `HttpMessageHandler` for offline Graph work. It lets the real
`GraphTenantCollector`, `GraphSdkTenantCollector` and `GraphAuthenticationProvisioner` run before a
live tenant exists, without a socket or port.

It serves the routes the product calls:

- **v1.0:** organization, domains, user/group/service-principal/site/team/device counts, directory
  roles and assignments, PIM eligibility, MFA registration, usage-report CSVs, subscribed SKUs,
  secure score, Defender incidents, applications and service-principal credentials.
- **beta:** Conditional Access policies.
- **Provisioning:** `POST /applications`, `POST /servicePrincipals`, `addKey`, `addPassword`,
  `owners/$ref`, Graph service-principal role resolution and idempotent `appRoleAssignments`
  (admin consent).

Tests use the production `CloudProfiles` endpoints and intercept them:

```csharp
using var graph = new MockGraph();
using var http = new HttpClient(graph, disposeHandler: false);
var collector = new GraphTenantCollector(tokens, http);
var snapshot = await collector.CollectAsync(auth);
```

`GraphSdkTenantCollector` exercises the same facts through `GraphServiceClient` and typed models;
`GraphCollectorFactory` keeps REST as the default and selects the SDK path when
`PURVIEW_GRAPH_TRANSPORT=sdk`. The collectors, provisioner and verifier share the
`IGraphTokenSource` seam; production call sites keep the `CloudProfiles` defaults.

`MockGraphTests` covers REST and SDK discovery against the same seeded snapshot and a complete
provisioning run (application, certificate, owner, seven app roles and 14 consent assignments,
granted twice to prove idempotency).

To serve the same routes over loopback for manual checks, run
`dotnet run --project tools/MockGraphHost`; see that project's README. The transport itself is
test-only and is never referenced by the product or by GitHub Actions.
