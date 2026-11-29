# Klarix branding

The single source for the brand assets. Copies elsewhere in the repository (frontend, installer, Unraid
template) are generated or copied from here and never edited by hand. All logo files are PNG with a transparent
background (32 bit, straight alpha), tightly cropped with a margin of 1 % of the long side. They are raster images: the
mark is 484 x 433 px plus margin, so it is never scaled up beyond the sizes below.

| File | Size (px) | Use |
|---|---|---|
| `branding.json` | - | Product name, publisher, tagline, description, repository, image, brand colours. The product name is read from here (frontend and installer images), not typed again. |
| `logo.png` | 494 x 443 | The mark, a coloured X (pink on the left, violet on the right, darker lens in the middle), for any background. Full source resolution. |
| `logo-256.png` | 256 x 230 | The same mark in the size the app uses (largest use 84 px wide, 3x for sharp screens). |
| `icon.png` | 494 x 494 | The mark centred on a square transparent canvas, pixel for pixel the same as `logo.png`, for app icons (for example the Unraid template). |
| `wordmark.png` | 1159 x 338 | "Klarix" with dark letters (`#1D1D1D`) and the coloured x, for light backgrounds. |
| `wordmark-white.png` | 1159 x 338 | The same wordmark with white letters and the coloured x, for dark backgrounds and the `#1e0838` brand panel. |
| `wordmark-mono-white.png` | 1159 x 338 | "Klarix" entirely in white, including the x. For placing next to or under the mark on dark backgrounds and the `#1e0838` brand panel, so the coloured X appears only once. |
| `wordmark-mono-dark.png` | 1159 x 338 | "Klarix" entirely in `#1D1D1D`, including the x. The same use on light backgrounds. |
| `favicon.ico` | 16, 32, 48 | Browser tab and shortcut icon, three sizes in one file. |
| `favicon-16.png`, `favicon-32.png`, `favicon-48.png`, `favicon-64.png` | 16, 32, 48, 64 (square) | The mark centred on a square canvas with a 3 % margin (none at 16 px). |
| `vorlagen/installer-wizard.html` | - | Template of the Windows installer images; `deploy/windows_server/assets/build-assets.ps1` renders it to the wizard bitmaps and `klarix.ico`. |

## Which file the app shows

| Place | File |
|---|---|
| Sign-in page (on the brand gradient, 300 px) | `wordmark-white.png` alone, no separate mark |
| Sidebar head, expanded (116 px), and top bar on narrow screens | `wordmark.png` in the light theme, `wordmark-white.png` in the dark theme |
| About page (168 px) | `wordmark.png` or `wordmark-white.png` by theme |
| Sidebar, slim rail (28 px) | `logo-256.png`: the wordmark does not fit, the mark stands in |
| Browser tab | `favicon.ico`, `favicon-32.png`, `favicon-16.png` |

`frontend/src/assets/brand/` holds copies of `logo-256.png` (as `logo.png`), `wordmark.png` and `wordmark-white.png`
(used by `frontend/src/components/brand/Logo.tsx`); `frontend/public/` holds copies of the favicon files.

## Colours

Measured from the pixels of the files.

| Token | Value | Use |
|---|---|---|
| `logoGradientStart` | `#fe3d82` | left (pink) end of the mark |
| `logoGradientEnd` | `#e51efd` | right (violet) end of the mark |
| `wordmarkGradientStart` | `#fe3c82` | pink end of the x in the wordmark (left) |
| `wordmarkGradientEnd` | `#e21cf7` | violet end of the x in the wordmark (right) |
| `wordmarkTextDark` | `#1D1D1D` | letters of `wordmark.png`; the whole of `wordmark-mono-dark.png` |
| `wordmarkTextLight` | `#FFFFFF` | letters of `wordmark-white.png`; the whole of `wordmark-mono-white.png` |
| `brandPanel` | `#1e0838` | fixed dark panel on the sign-in page |

The colours of the app interface itself are theme tokens (light and dark) in `frontend/src/styles/variables.css`.

## Usage rules

- Dark-letter wordmark on white or very light backgrounds, the white-letter version on dark or coloured ones. Never
  stretch, recolour, rotate or add effects; scale proportionally only (the mark is not square: 494 x 443).
- Keep clear space around the mark of at least a quarter of its width (the files carry only a 1 % margin, the clear
  space is added when placing them).
- The single-colour wordmarks (`wordmark-mono-white.png`, `wordmark-mono-dark.png`) are for the rare case that the wordmark has to
  stand right next to the coloured mark, so the X appears only once. The app itself uses the versions with the coloured x.
- The mark alone for small sizes (icon, favicon, 55 px wizard image), the wordmark below or next to the mark for large
  areas. Where the wordmark fits it is used alone; the mark stands in only where the wordmark cannot (rail, icons).
- Do not enlarge the PNG files beyond their pixel size; for print or posters a vector or a higher-resolution drawing
  would be needed.
- For text use the real text "Klarix", not the image.

## Tagline

German: "Deine Finanzen – klar im Blick". English: "Your finances – clear at a glance" (chosen by the owner, 2026-11-28; spaced en dash so it fits on one line, 2026-11-29). It is shown as the one-line claim on the sign-in page.
