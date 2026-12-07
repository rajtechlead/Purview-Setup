# Mock Graph host

Dev-only loopback host for the test mock in
`tests/PurviewCopilot.Tests/MockGraph/MockGraph.cs`. It serves the same Graph routes over HTTP so
discovery and provisioning can be exercised manually before a live tenant run.

```bash
dotnet run --project tools/MockGraphHost -- --port 5005
```

It binds only to `127.0.0.1`. It is not referenced by the app, the test suite, or GitHub Actions,
and production code still uses the `CloudProfiles` endpoints.

## Manual checks

```bash
curl -s http://127.0.0.1:5005/v1.0/organization
curl -s 'http://127.0.0.1:5005/v1.0/users?$filter=accountEnabled%20eq%20true&$top=1&$count=true'
curl -s http://127.0.0.1:5005/beta/identity/conditionalAccess/policies

curl -s -X POST http://127.0.0.1:5005/v1.0/applications \
  -H 'Content-Type: application/json' \
  -d '{"displayName":"Manual mock app","appRoles":[{"value":"ApplicationAdministrator"}]}'

curl -s -X POST http://127.0.0.1:5005/v1.0/servicePrincipals \
  -H 'Content-Type: application/json' \
  -d '{"appId":"manual-app-id"}'
```

The mock accepts any bearer token, so manual Graph calls can include
`-H 'Authorization: Bearer dev-token'` if a client requires it. State is in memory and resets when
the host stops. Use `Ctrl+C` to stop it.

## Point the CLI at the mock

Start the host, then add `--mock-graph` to an assessment. The flag accepts only a loopback
HTTP(S) origin, uses a dev token instead of Entra, and switches the CLI to the in-memory secret
protector so a Linux or throwaway Windows profile can run it. Production commands without the
flag keep the real cloud endpoints.

```bash
pgc assess --mock-graph http://127.0.0.1:5005 \
  --tenant mock --client mock --client-secret dev \
  --data-dir /tmp/pgc-mock --format json --out /tmp/pgc-mock.json
```

The same override is used by `GraphCollectorFactory`, `ConnectionVerifier` and
`GraphAuthenticationProvisioner`, so provisioning exercises the same dev endpoint. It is not a
production setting and rejects non-loopback URLs.
