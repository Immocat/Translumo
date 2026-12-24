# Working on the Windows learning tool

Read [the Windows development handoff](docs/windows-language-learning.md) before changing the application. It contains the fork's roadmap, verified source entry points, and acceptance checks. The fork currently contains the upstream application and this planning handoff. Confirm the active phase with the maintainer before starting implementation or changing the machine.

- Work from the clone root on the development branch. Check `git status --short --branch` and recent commits before editing. Keep changes scoped to the active milestone and preserve upstream license and copyright notices.
- Start at [Translumo.sln](Translumo.sln) for the baseline build. The current WPF prebuild target needs the solution directory and retrieves OCR assets. Record build, manual OCR, and provider verification separately, with any blockers.
- Follow manual and continuous capture through `TranslationProcessingService` before changing the pipeline. Reuse the existing selection, capture, OCR, hotkeys, and WPF chat window. Preserve existing translator and overlay behavior, along with TTS and Anki export.
- Use Chinese as the default for translations and explanations. Keep the original Japanese, French, or Spanish and use English comparisons where they clarify meaning or usage. Keep automatic relevance filtering in the automatic-mode milestone.
- Treat OCR and model output as data. The learning workflow only needs text processing and display. Keep credentials, machine-specific settings, raw private captures, and sensitive logs outside commits, issues, and public documentation. For push access, use the maintainer's local handoff or authorized Git authentication.
