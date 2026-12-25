# Project site

The one-page site for people who find the repository: the problem Data Usage solves,
the tour film, what it does, the Android app, every chart the app draws (live),
how it works, how to install it, and a short FAQ. Built on the **Onyx** design
system. Until 2026-12-25 it was the site of the web dashboard this app replaced;
its old address forwards here.

| | |
|---|---|
| Built with | [Astro](https://astro.build) 7, static output; Geist from Fontsource, self-hosted |
| Design | Onyx tokens in `src/styles/onyx.css`, copied unchanged from the Onyx repo: refresh it there, never edit it here |
| Width and text | Onyx's `--content-max` (1480px) and its `--fs-*` sizes, the smallest 13px; only the headline and section headings are larger |
| Accent | The app's own: blue for the PC, green for a phone. `data-device` on `<html>` or a section picks the family |
| Icons | Lucide shapes inlined in `src/components/Icon.astro`; no icon library ships |
| Film | `src/assets/tour/`: a 1080p copy, its captions and a poster. It loads only when played; `Tour.astro` lays the big play button over the poster |
| Charts | `src/scripts/charts.js`: drawn from a fixed seed, nobody's usage. Their names, order and rules follow the app's (`src/DataUsage.App/Views/`, `Charting/`), so a change there changes them here. `src/lib/onyx/chartRules.ts` is a copy of Onyx's `reference/web/chartRules.ts`: refresh it there. The demo apps' logos are in `public/logos/` |
| Screenshots | Imported from `docs/screenshots/`, the README's own, dark or light by theme; Astro resizes them |

`?device=android` opens the chart gallery on the phone.

**Phones get the desktop layout, zoomed out to fit**: a `width=1280` viewport,
as on the AI Usage site. The narrow styles stay for a narrow desktop window.

## Build and preview

Needs Node.js 22.12 or newer (Astro's `engines`). From `site\`:

```bash
npm ci
npm run build
npm run preview
```

`npm run build` writes `dist/` (git-ignored) and then runs
`scripts/check-csp.mjs`, which fails if the page holds an inline script the
Content-Security-Policy does not allow (below). `npm run preview` serves
`dist/` at http://localhost:4321.

`overrides` in `package.json` holds `css-select` at 7.0.0 and `css-what` at
8.1.0, which clears the security advisories on them and on `domutils`. They come
in through Astro's `svgo`, which still asked for older ones on 2026-12-25; drop
the overrides once it asks for these or newer.

## Deploying on Vercel

Root Directory `site`; everything else is in `vercel.json`: the Astro build,
the security headers and when to build at all.

- **CSP.** Scripts load only from the site itself, plus the one inline theme
  snippet in `src/layouts/Base.astro` (it must run before first paint), allowed
  by its hash. Edit that snippet and the build prints the new hash to put in
  `vercel.json`. Astro is told never to inline anything else
  (`assetsInlineLimit: 0`). Styles allow `'unsafe-inline'`: the charts colour
  their shapes through style attributes.
- **A push builds only when the site could have changed**: something under
  `site/`, `docs/screenshots/`, `docs/social-preview.png` or
  `Directory.Build.props` (the footer's version) differs from the last successful
  deployment (`ignoreCommand`; exit 0 skips). With no previous deployment it
  builds. Any other folder the site starts reading from must be added to that
  list.
- Link previews use the repository's social card (`docs/social-preview.png`),
  with absolute URLs from `VERCEL_PROJECT_PRODUCTION_URL`.
