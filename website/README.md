# Wellhead Dynamics website

The public site for Wellhead Dynamics: two static pages with no build step.

## What is here

| Path | Contents |
|---|---|
| `index.html` | The landing page. Layout and colors are written inline on each element. |
| `screens.html` | Every screen of the product: one picture for each mockup in `docs/mockups`, grouped by subject. |
| `css/styles.css` | Page basics: background, link colors, focus outline. |
| `images/` | Photos, app screen mockups (`screen-*.jpg`), the logo and the favicon. |
| `images/mockups/` | The pictures on `screens.html`: each mockup picture as a JPEG, and a 660-pixel-wide `-thumb` copy for the grid. |
| `robots.txt`, `sitemap.xml` | Search engine crawl files. |
| `images/og-image.jpg` | The 1200×630 picture shown when the page is shared. |
| `images/CREDITS.md` | Where each photo came from and its license status. |

## View it locally

From this folder:

```bash
python -m http.server 8080
```

Then open `http://localhost:8080`.

## Publish it

Upload the folder as it is to any static host (GitHub Pages, Cloudflare Pages, Netlify, or a folder on a web server). Nothing needs compiling.

## Before going live

- **Photo licenses.** Read `images/CREDITS.md`. Most of the photos are Unsplash+ files, which need an active Unsplash+ subscription, and this repository is public.
- **Address.** The canonical URL, Open Graph and X tags, structured data, `robots.txt` and `sitemap.xml` all assume the site is served at `https://wellheaddynamics.com/`. If the address differs (for example `www.` or a subfolder), search and replace that URL in `index.html`, `robots.txt` and `sitemap.xml`.
- **Fonts.** Barlow Condensed and Inter load from Google Fonts.
- **Live demo.** The home page's "Live demo" section and the top bar link point at a test operator on the live site, `https://test-tenant.app.wellheaddynamics.com/`, and print its user name and password. That sign-in is public on purpose: use it for nothing else, and change the page whenever the demo's address or sign-in changes. The page says the data is reset every 12 hours; that is done by hand.
- **App screens.** The `screen-*.jpg` images are crops of the mockups in `docs/mockups`, with fictional demo data. Replace them with real screenshots when the app is ready to show.
- **Screens page.** The pictures in `images/mockups/` are copies of `docs/mockups/stage-*/images/*.png`. When a stage adds mockups, add a JPEG and a `-thumb.jpg` for each, and a `<figure>` for it in `screens.html` under the heading it belongs to. The mockups are designs; a built screen can differ in small ways.
- **Contact.** Licensing enquiries go to sales@wellheaddynamics.com, matching `COMMERCIAL.md`.
