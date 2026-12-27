# Recordings

Output of the real CLIs, driven the way `AcpSession` does: `codex-acp` 2.18.0 with Codex 0.180.0, Gemini CLI 0.74.1 and Grok 1.0.116. The model behind them was a local mock API, so the text is made up, but every line was written by the CLI. Long lists are shortened, and paths and session ids replaced.

`codex.jsonl` and `gemini.jsonl` answer `initialize`, `session/new` and two prompts. The second prompt edits a file after asking. `grok.jsonl` ends after the model was changed, because Grok always talks to its own server.
