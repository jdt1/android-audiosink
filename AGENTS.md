# Project instructions

Read README.md, docs/development.md and docs/validation.md before changing the audio path.

- Remote owner is `jdt1`, explicitly requested. The repository is private while public-readiness work is prepared; change visibility only on an explicit user instruction to publish it publicly.
- Target Windows 11 and Samsung Galaxy A32; Wi-Fi/LAN only, music is the initial use case.
- A third-party audio driver must have a free private-use option. Never equate a trial with free use.
- Keep capture, networking and playback threads separate; bound queues and preserve sequence/loss information.
- Wire changes require updating both implementations, the protocol document and shared fixtures/tests.
- Keep keys, installers, build outputs and local machine settings out of Git.
- Report build, emulator and physical-device results separately. Never claim latency or audible quality from a build.
- Keep project findings here. Apply the shared procedures supplied by the user's workspace instructions.
