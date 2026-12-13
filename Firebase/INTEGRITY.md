# Race result trust boundary

Operator choice confirmed on 2026-11-07: use secured training for now. Keep
competitive publication disabled until independent simulation hosting exists.

The current multiplayer transport supplies positions from a player-controlled
Unity process. Authentication, ingress timestamps, ordered swept gates, rolling
speed/acceleration budgets and excursion rules reject many invalid streams, but
a modified client can fabricate a plausible stream. This is **telemetry-only
training**, not proof that the published car physics produced the trajectory.

`sample` therefore never writes a competitive leaderboard row. Existing rows
with only `verified: true` are excluded from the competitive board. The board
also excludes rows from another geometry hash. Local practice records remain
local practice records.

## Authoritative simulation boundary

`attest` is fail-closed. It accepts only an Ed25519 proof from a public key in the
operator's `NEON_AUTHORITY_PUBLIC_KEYS` JSON map. No key is shipped to the Unity
client. Every proof binds the user, attempt UUID, fresh nonce, vehicle/class,
exact track hash, 100 Hz start/finish/sector ticks, penalty total, private
transcript digest and a short expiry. Canonical serialization is implemented in
`authority.js`. Replays cannot be attached to a new attempt. Private attempt CAS
writes cannot resurrect a cancellation or overwrite a new attempt.

There is currently **no authoritative Unity simulation producer or hosting
instance** connected to this boundary. Do not configure a key on a service that
merely signs client telemetry; that would recreate the original vulnerability.
Until a genuine operator-controlled simulation is deployed, online competitive
publication is deliberately unavailable. The client explicitly labels this as
training. A signature verifier alone is not an anti-cheat simulation server.

A future producer must authenticate and replay-protect ordered *inputs*, run
the selected vehicle/calibration and collision scene on its own 100 Hz Unity
physics ticks, and derive gates, sectors, penalties and finish itself. Clients
may predict/render; their pose, lap total and clock cannot establish truth.
Unity physics is not assumed bit-identical across computers. The backend's
trajectory plausibility checks remain a second boundary, not a substitute.

## Rules and tests

Ordinary excursions beyond the grace interval cost three seconds once per
excursion. Meaningful shortcut distance, a long advancing off-track route,
teleportation, invalid chronology or an omitted/reversed gate invalidates the
attempt. Delivery jitter shares a rolling movement budget; every packet does
not receive a new latency allowance. Slow loading gaps spend real elapsed time.

Run `npm ci` then `npm test` inside `Firebase/functions`. Tests include directed
full-manifest laps, sector/speed bounds, packet jitter and floods, excursions,
signature tampering/expiry, legacy board exclusion and real local HTTP CAS
interleavings with cancel/restart. They use no production users or database.

## Updating the existing service

Use `node Firebase/deploy-render.js --update-only --service-id <existing-id>
--expected-source-sha <currently-deployed-hash>`
only after exporting current track geometry and passing tests. The command
requires the existing protected credential, checks the service owner/name/free
plan, includes `authority.js` in the source bundle and updates only owned
environment keys in one complete update, preserving independent settings and
keeping a DPAPI-protected rollback outside the repository. It does not provision a service, account, credential or IAM
permission in this mode. Never commit credentials, signing private keys or
environment dumps. `/health` identifies the deployed verification contract and
bundle hash without revealing secrets.
