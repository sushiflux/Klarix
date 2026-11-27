# Fluxo branding

The single source for the brand assets. Copies elsewhere in the repository (frontend, installer, Unraid
template) are generated or copied from here and never edited by hand.

| File | Use |
|---|---|
| `branding.json` | Product name, publisher, description, repository, brand colours, font. The product name is read from here (frontend and installer images), not typed again. |
| `logo.svg`, `logo-white.svg`, `logo-black.svg` | The mark (square with the arrow). Colour version on light backgrounds, white or black where one colour is needed. |
| `wordmark.svg`, `wordmark-white.svg`, `wordmark-black.svg` | The "FLUXO" lettering (text as paths, no font needed). |
| `vorlagen/installer-wizard.html` | Template of the Windows installer images; `deploy/windows_server/assets/build-assets.ps1` renders it to the wizard bitmaps and the icon. |

## Colours

| Token | Value | Use |
|---|---|---|
| `logoGradientStart` | `#FF367D` | start of the mark gradient (pink) |
| `logoGradientEnd` | `#EA20FF` | end of the mark gradient (violet) |
| `wordmarkGradientStart` | `#FF2C72` | start of the lettering gradient |
| `wordmarkGradientEnd` | `#F12ECB` | end of the lettering gradient |

The colours of the app interface itself are theme tokens (light and dark) in `frontend/src/styles/variables.css`.

## Font

Inter (SIL Open Font License 1.1), https://github.com/rsms/inter.

## Usage rules

- Colour logo on white or very light backgrounds, the white version on dark or coloured ones. Never stretch,
  recolour, rotate or add effects.
- Keep clear space around the mark of at least a quarter of its width.
- Mark alone for small sizes (icon, favicon, 55 px wizard image), lettering below the mark for large areas.

## Tagline

Not decided yet. Until then the descriptive line in `branding.json` is used where a short text is needed.
