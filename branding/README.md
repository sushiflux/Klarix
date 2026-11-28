# Klarix branding

The single source for the brand assets. Copies elsewhere in the repository (frontend, installer, Unraid
template) are generated or copied from here and never edited by hand. All SVG files are tightly cropped, have a
transparent background and contain no font references (the lettering is outlines).

| File | Use |
|---|---|
| `branding.json` | Product name, publisher, tagline, description, repository, image, brand colours, font. The product name is read from here (frontend and installer images), not typed again. |
| `logo.svg` | The mark (two crossing angles forming an X) with the pink-to-violet gradient, for any background. |
| `logo-white.svg`, `logo-black.svg` | The mark in one colour (white, black `#0B0B0B`) where a single colour is needed. |
| `wordmark.svg` | "Klarix" with dark text (`#1A1A1A`) and the gradient x, for light backgrounds. |
| `wordmark-white.svg` | "Klarix" with white text and the gradient x, for dark backgrounds and the `#1e0838` brand panel. |
| `wordmark-mono-black.svg`, `wordmark-mono-white.svg` | "Klarix" completely one colour (`#0B0B0B`, `#FFFFFF`), for print, stamps and one-colour media. |
| `lockup.svg`, `lockup-white.svg` | Mark and lettering side by side (dark text for light grounds, white text for dark grounds). |
| `favicon.svg` | Simplified mark for 16 and 32 px (no sparkle, narrower centre). Gradient colours, legible on light and dark browser tabs. |
| `vorlagen/installer-wizard.html` | Template of the Windows installer images; `deploy/windows_server/assets/build-assets.ps1` renders it to the wizard bitmaps and `klarix.ico`. |

## Which file the app shows

| Place | Mark | Lettering |
|---|---|---|
| Light theme | `logo-black.svg` (sidebar, About) | `wordmark.svg`: dark text, gradient x |
| Dark theme | `logo-white.svg` | `wordmark-white.svg`: white text, gradient x |
| Sign-in brand panel (`#1e0838`) | `logo-white.svg` or `logo.svg` | `wordmark-white.svg` |

`frontend/src/assets/brand/` holds copies of `logo.svg`, `logo-white.svg`, `logo-black.svg`, `wordmark.svg` and
`wordmark-white.svg` (used by `frontend/src/components/brand/Logo.tsx`). The one-colour lettering is not used in the app.

## Colours

| Token | Value | Use |
|---|---|---|
| `logoGradientStart` | `#fd3f7b` | left end of the mark gradient (pink); the full gradient runs `#fd3f7b`, `#fe358b`, `#fc2f9f`, `#f32cc3`, `#e325e3`, `#d723fc`, `#cf27ff` |
| `logoGradientEnd` | `#cf27ff` | right end of the mark gradient (violet) |
| `wordmarkGradientStart` | `#fe3a93` | start of the gradient in the x (bottom left) |
| `wordmarkGradientEnd` | `#d12cfc` | end of the gradient in the x (top right) |
| `wordmarkTextDark` | `#1A1A1A` | text of `wordmark.svg` |
| `wordmarkTextLight` | `#FFFFFF` | text of `wordmark-white.svg` |
| `monoBlack`, `monoWhite` | `#0B0B0B`, `#FFFFFF` | one-colour versions |
| `brandPanel` | `#1e0838` | fixed dark panel on the sign-in page |

The colours of the app interface itself are theme tokens (light and dark) in `frontend/src/styles/variables.css`.

## Font

Inter Tight Bold (700), SIL Open Font License 1.1, Copyright 2022 The Inter Project Authors,
https://github.com/rsms/inter-tight (licence text: https://openfontlicense.org). Only the outlines of the letters "Klari"
are embedded as paths in the SVG files. No font file is shipped, so the licence text does not have to be shipped; this
note is the attribution.

## Usage rules

- Colour wordmark on white or very light backgrounds, the white-text version on dark or coloured ones. Never stretch,
  recolour, rotate or add effects. The lettering is always the bold version.
- Keep clear space around the mark of at least a quarter of its width (the files are cropped tightly, the clear space
  is added when placing them).
- Mark alone for small sizes (icon, favicon, 55 px wizard image), lettering below or next to the mark for large areas.
- The mark uses an SVG mask (the sparkle is a real hole); browsers, Inkscape and librsvg render it.

## Tagline

German: "Deine Finanzen. Klar im Blick." English: "Your finances. Clear at a glance." (chosen by the owner, 2026-11-28).
