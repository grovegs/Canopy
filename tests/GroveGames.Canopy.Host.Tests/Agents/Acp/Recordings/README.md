# Recordings

Output of the real CLIs, driven the way `AcpSession` does: `codex-acp` 2.18.0 with Codex 0.180.0, Gemini CLI 0.74.1, Antigravity CLI 1.6.2 and Grok 1.0.116. The model behind them was a local mock API, so the text is made up, but every line was written by the CLI. Canopy does not offer Gemini CLI, but its recording stands for agents with an older form of the protocol. Long lists are shortened, and paths and session ids replaced.

`codex.jsonl`, `gemini.jsonl` and `antigravity.jsonl` answer `initialize`, `session/new` and two prompts. The second prompt edits a file after asking. `grok.jsonl` ends after the model was changed, because Grok always talks to its own server.
