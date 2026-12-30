# ActionsServer authentication

The ActionsServer and WOL-e firmware must be updated together. Legacy GET
requests, including those with a `key` or `action` query parameter, are no
longer accepted. In the full setup wizard, generate a new action key, install
the updated ActionsServer on each PC, and reflash the updated firmware. When
setting up another PC, enter the same key used for the WOL-e device.

The installer builds ActionsServer from source when the WOL-e project builds;
the Windows .NET 8 Native AOT prerequisites, including the C++ build tools,
are required. Do not distribute an old `ActionsServer.exe`.

The device obtains a short-lived, single-use challenge and sends a signed POST
for the requested action. The key is not sent in the request, but transport is
still HTTP: action names and responses are visible and can be interfered with
on the network. Do not expose the server to the internet or untrusted networks.
The installer protects Wi-Fi, Sinric and action credentials in provisioning.json
with Windows DPAPI for the current Windows user. Existing installer settings are
migrated when loaded. Installing or reinstalling ActionsServer with the updated
installer protects the key in actions-service/config.json; older server
installations continue to use their existing configuration until reinstalled.
Use the same Windows account for setup and the scheduled ActionsServer task.
Protected settings generally cannot be transferred to another PC or Windows
account. Protect backups of any older plaintext files, and re-enter credentials
if the Windows account or its DPAPI keys are lost. DPAPI does not protect
against malicious code running as the same user, and does not encrypt device
storage or USB provisioning.

To configure another PC, export the current key from **WOL-e Device Secret**
and import the `.wolekey` file on **Enhanced Actions Secret**. The transfer
file is plaintext: anyone who obtains it can use the action key. Transfer it
privately, delete it when no longer needed, and keep it out of shared folders
and backups. Importing changes the key only when the wizard settings are saved.

The installer registers the interactive, least-privilege scheduled task directly
with Windows Task Scheduler and starts the server through that task. The server
and NirCmd still reside in the user's writable profile; another process running
as that user can replace them and affect the account. Use a protected installer
and binary location for production distribution.

Network setup writes its latest operation output to
`%ProgramData%\WOL-e\Logs\network.log`, restricted to administrators and
SYSTEM. The log can contain network adapter names, IP and MAC addresses; it
should not contain credentials. It is reset when the next entry would exceed
1 MiB. The app refuses unsafe existing log locations rather than changing
their permissions. If logging fails after a network operation completes, it
reports that separately so the operation is not mistaken for having failed.

To run the authentication integration tests, build ActionsServer and set
`WOLE_ACTIONS_SERVER_DLL` to the built DLL, then run:

```
python -m unittest discover -s WOLe/ActionsServer/tests -v
```
