# Three-in-One Ver1.081 release trace

Creator source: the November 29, 2026 Ver1.081 RAR from Telegram, 607,957,913 bytes. SHA-256: 8f94c822f71a1e3010f3982145cc4bccb89c08ef498c85d09badf73c02c10e97.

The creator bundle has 5,230 files. Compared with Ver1.071, it adds 56 image files and changes 14 files. The complete native manifest has 11,797 paths and is built from exact GoRPG 1.23 and creator file hashes. The launcher package contains the recipe, hashes and English overlay. Players supply the original game files.

The matching English pack retains 35,014 existing entries and adds 41 reviewed entries for the changed display text, including the succubus/lust demon distinction in Mashiro's dialogue. New skill text keeps the native turn counts, thresholds and stat names. Control tags and line boundaries are checked before packaging.

The creator log bundled with 1.081 agrees with both supplied Telegram announcements. See the [game developer notes](../GAME%20MOD%20CHANGELOG.md#ver108--november-29-2026) and [upgrade instructions](../UPGRADE%20PATHS.md).

## Native verification

A real installation from clean GoRPG 1.23 and the creator RAR matched all 11,797 target files. The same install carried 16 Ver1.071 saves forward byte-for-byte and kept the runtime save branch separate. The mixed-source checks recovered the exact target from older native files, nested extracts and a renamed partial ZIP. A missing exact file stopped installation before creating output. All 12 supported earlier 3.3.5 builds have a forward route.

Both images show the same skill help window, rendered by the Ver1.081 game. The first uses the older English dictionary. The second uses the new dictionary with the 1.081 translation. The same native run checked the café choice, Mashiro's speaker token, the Midas Touch and Ice skill effects, and the Memory Library and wardrobe adapters.

| Before | After |
| --- | --- |
| ![Ver1.081 skill help with the previous English dictionary](images/v1081-skill-before.png) | ![Ver1.081 skill help with complete English text](images/v1081-skill-after.png) |

These were focused native display and install checks. No player saves were opened during rendering, and the entire story was not replayed.
