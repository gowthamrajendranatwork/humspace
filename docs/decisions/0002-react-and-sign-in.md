# 2. React and sign-in

**Decided:** React with TypeScript and Vite, drawn in the browser, served by the API from the same address. shadcn/ui components on Base UI. Entra signs people in, and the API gives the browser a cookie.

- **Drawn in the browser, not on the server.** Every screen is behind sign-in, so search engines never see it. Next.js would add a Node server to patch, deploy and roll back.
- **Served by the API, not hosted separately.** One release and one rollback cover both, and there is no cross-site setup.
- **A cookie, not tokens in the browser.** A malicious script on the page cannot read the cookie. It ends after 8 hours, so someone removed from Entra loses access within a day.
- **A header on every change.** Another site can make a browser send the cookie, but cannot add `X-Requested-With`. The API refuses changes without it.
- **Cookie keys in the database.** Every copy of the API, old or new, must read the same cookies. Anyone who can read that table can sign in as anyone, so protect it like passwords. Azure Key Vault can encrypt the keys when the risk justifies it.
- **No client secret.** The API proves which app it is with its managed identity.
- **Files from the version's own address.** During a release, 10% of requests go to the new version. A new page could ask the old version for a script it does not have, so each page loads its files from the address of its own version.

**What remains:** a new page can still send API calls to the old version during a release. Add the endpoint in one release, and the screen that needs it in the next.

**What would change our minds:** public pages that must rank in search (send those as finished HTML), a separate team for the UI, or a mobile app (the API already accepts tokens).
