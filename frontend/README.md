# Klarix frontend

React 19 + TypeScript + Vite single-page app of Klarix. In production the ASP.NET Core backend serves the build
(`frontend/dist`); during development Vite proxies `/api` to the backend.

## Commands

```bash
npm ci            # install exactly the locked versions
npm run dev       # dev server with hot reload
npm run build     # typecheck (tsc -b) and production build
npm run lint      # ESLint
```

Product overview, installation and changelogs are in the [README of the repository](../README.md).

## License

PolyForm Shield License 1.0.0, see [LICENSE](../LICENSE) and [NOTICE](../NOTICE) in the repository root.
