# Privacy

This is about the Canopy apps for desktop, phone and tablet, made by Grove Games.

**Canopy collects nothing.** We run no server for it. It has no account, no analytics, no ads and no crash reports. We never see your games, your chats or your devices.

## What stays on your devices

Canopy keeps its data in the `.canopy` folder in your home folder, readable by you only: open tabs, chats, files you attached, logs of your games and engines, and the devices you allowed. The mobile app keeps only the computers you added and its own key.

To remove it, delete the app and that folder. Look into `.canopy/worktrees` and `recovered` first. They can hold work on your games that is nowhere else.

## What leaves your devices

- **To your agent.** Canopy hands your messages, attached files and answers to the agent you installed. The agent sends them, and what it reads in your project, to its maker, under your account and that maker's privacy policy. Canopy does not see your password or keys.
- **To GitHub.** Once a day, and when it starts, the desktop app asks GitHub whether there is a newer version. GitHub sees your internet address, as with every page you open, and nothing about you or your games. Canopy downloads a new version only when you say so.
- **To GitHub, for HTML games.** When you agree to add the browser that runs HTML games, Canopy downloads Electron from GitHub. GitHub sees your internet address.
- **To Cisco.** On Windows and Linux, Canopy downloads the video codec OpenH264 from Cisco the first time a device connects. Cisco sees your internet address, and nothing about you or your games. You can turn it off in Settings.
- **Between your own devices.** When you turn on access from other devices, your tabs, chats and the picture of the game go from one to the other. The connection is encrypted from device to device. On the same network it is direct. From another network it goes through Cloudflare, which sees the internet addresses of your devices and how much is sent, but not what. For that, Canopy downloads the program `cloudflared` from GitHub when you turn access on. It runs while Canopy is open and access is on.

Engines, browsers and the games you make can send data of their own. That is between you and their makers.

## Questions

Write to [hello@grove.gs](mailto:hello@grove.gs). When this text changes, its [history](https://github.com/grovegs/Canopy/commits/main/PRIVACY.md) shows how.
