# Vendored web assets

These files are stored in the repository so the PCShutdown web interface does
not depend on a CDN or an internet connection. They are unmodified files from
the official npm packages.

| Package | Version | License | Source |
|---|---:|---|---|
| [Bootstrap](https://www.npmjs.com/package/bootstrap) | 5.3.9 | MIT | `bootstrap-5.3.9.tgz` from the npm registry |
| [Bootstrap Icons](https://www.npmjs.com/package/bootstrap-icons) | 1.13.2 | MIT | `bootstrap-icons-1.13.2.tgz` from the npm registry |

Package integrity checked against the npm registry (`dist.integrity`):

- Bootstrap: `sha512-20cU0rcfw8WdxtVbmfU+xT2EjvVTw9Ror/h1Qvd7DXCujRg8OO9mdBCsmTHdJFf3BuadmBNJtgIuUXsBqSkk/w==`
- Bootstrap Icons: `sha512-fAU1Ly3dH7hwRg+CB8EZ0Vl0fF80zgXHeUVJyfUOKzoURr+TbwISbCW5tKUoQLERaWYG2emTCybcPbD96hdD1A==`

Included files:

- `bootstrap/bootstrap.min.css` — `dist/css/bootstrap.min.css`
- `bootstrap/bootstrap.bundle.min.js` — `dist/js/bootstrap.bundle.min.js` (includes Popper)
- `bootstrap/LICENSE` — package license
- `bootstrap-icons/bootstrap-icons.min.css` — `font/bootstrap-icons.min.css`
- `bootstrap-icons/fonts/bootstrap-icons.woff2` — `font/fonts/bootstrap-icons.woff2`
- `bootstrap-icons/fonts/bootstrap-icons.woff` — `font/fonts/bootstrap-icons.woff`
- `bootstrap-icons/LICENSE` — package license

The application-specific `app.css` and `app.js` live one directory above this
folder and do not contain third-party code.
