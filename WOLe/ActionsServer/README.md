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
The installer and server currently store the key in local configuration files;
this change does not encrypt those files or protect the firmware on the device.

To run the authentication integration tests, build ActionsServer and set
`WOLE_ACTIONS_SERVER_DLL` to the built DLL, then run:

```
python -m unittest discover -s WOLe/ActionsServer/tests -v
```
