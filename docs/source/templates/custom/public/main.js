export default {
    iconLinks: [
        {
            icon: 'github',
            href: 'https://github.com/linq2db/linq2db',
            title: 'Linq To DB'
        }
    ],
    start: () => {
        // docfx opens external links in a new tab only inside <article>; do the same for the navbar,
        // footer and TOC, which docfx renders after start() runs - hence a click handler, not a pass.
        if (document.querySelector('meta[name="docfx:disablenewtab"]')?.content !== 'true') {
            document.addEventListener('click', e => {
                const a = e.target.closest?.('a[href]');
                if (a && !a.target && /^https?:$/.test(a.protocol) && a.hostname !== window.location.hostname) {
                    a.target = '_blank';
                    a.rel = 'noopener noreferrer';
                }
            });
        }

        // WCAG fixes for docfx's own markup:
        // - the theme picker is an <a> dropdown toggle without a role or href: aria-expanded is not allowed
        //   on it and Tab skips it; href="#" as on docfx's nav dropdowns (Bootstrap prevents the navigation);
        // - a code block that scrolls sideways must be reachable from the keyboard to be scrolled.
        const fixDropdowns = () => {
            for (const a of document.querySelectorAll('a[data-bs-toggle="dropdown"]:not([role])')) {
                a.setAttribute('role', 'button');
                if (!a.hasAttribute('href'))
                    a.setAttribute('href', '#');
            }
        };
        new MutationObserver(fixDropdowns).observe(document.body, { childList: true, subtree: true });
        fixDropdowns();

        //   Observed rather than checked once: the column narrows when docfx renders the TOC later on.
        const scrollers = new ResizeObserver(entries => {
            for (const { target: code } of entries) {
                if (code.scrollWidth > code.clientWidth)
                    code.setAttribute('tabindex', '0');
                else if (code.getAttribute('tabindex') === '0')
                    code.removeAttribute('tabindex');
            }
        });
        // article code scrolls in its <code>; the landing demo and steps scroll in a <pre> with no <code>
        for (const code of document.querySelectorAll('pre > code, pre.demo-code, pre.landing-step-code'))
            scrollers.observe(code);

        // A section with a menu of its own (command-line tool, analyzers, release notes) replaces the
        // documentation menu: link back to it above the section's menu.
        const meta = name => document.querySelector(`meta[name="docfx:${name}"]`)?.content;
        const toc = document.getElementById('toc');
        if (toc && meta('tocrel')) {
            const docs = new URL(`${meta('rel') ?? ''}documentation/`, window.location.href);
            const menu = new URL(meta('tocrel'), window.location.href);
            if (menu.pathname.startsWith(docs.pathname) && menu.pathname !== `${docs.pathname}toc.html`) {
                const up = document.createElement('a');
                up.className = 'toc-up';
                up.href = `${docs.href}index.html`;
                up.innerHTML = '<i class="bi bi-arrow-up" aria-hidden="true"></i> Documentation';
                toc.before(up);
            }
        }

        // Copy button for the install command on the landing page
        const copyIcon = '<i class="bi bi-clipboard" aria-hidden="true"></i>';
        const doneIcon = '<i class="bi bi-check2" aria-hidden="true"></i>';

        for (const box of document.querySelectorAll('.landing-install')) {
            const code = box.querySelector('code');
            if (!code || !navigator.clipboard)
                continue;

            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'landing-copy';
            button.title = 'Copy';
            button.setAttribute('aria-label', 'Copy the install command');
            button.innerHTML = copyIcon;

            button.addEventListener('click', async () => {
                await navigator.clipboard.writeText(code.textContent.trim());
                button.innerHTML = doneIcon;
                button.setAttribute('aria-label', 'Copied');
                setTimeout(() => {
                    button.innerHTML = copyIcon;
                    button.setAttribute('aria-label', 'Copy the install command');
                }, 2000);
            });

            box.appendChild(button);
        }
    }
}
