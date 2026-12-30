# Security

Whoever controls Canopy controls an agent that can run commands on your computer. We take reports seriously, also small ones.

## Report a problem

Please do not open a public issue. Use [**Report a vulnerability**](https://github.com/grovegs/Canopy/security/advisories/new) on GitHub, or write to [hello@grove.gs](mailto:hello@grove.gs) with "Canopy security" in the subject.

Tell us what an attacker needs and what they get, the steps to repeat it, and the version or commit. We answer as soon as we can, keep you informed until it is fixed, and name you in the release notes if you like.

Only the newest version gets fixes.

## What Canopy promises

A way around any of these is a vulnerability:

- Nothing can be reached from another device until the user turns on access. An open HTML game, and on Windows an open Godot game, sends its picture to Canopy over a local port, which only this computer can reach and which takes nothing without a secret.
- Every connection is authenticated before any message is handled, also on the local network. A device needs a link that works once and for 5 minutes, and the user has to allow it.
- Traffic is encrypted from device to device. Both sides prove their identity with a key of their own.
- A removed device cannot connect again.
- Canopy never sees or stores the credentials of an agent, and never answers a permission request for the user.
- Files in `~/.canopy` are readable by the user only.

[Section 9 of the design document](docs/design.md#9-security) explains how.

## What it does not protect from

- **A device you allowed.** It can do everything your agents can do. Remove it if you lose it.
- **What an agent does with your permission.** Agents follow their own rules for what they ask. Problems in an agent or an engine belong to its maker.
- **Someone who already controls your user account.**
