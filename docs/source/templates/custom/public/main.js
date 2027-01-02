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
        // code scrolls in its <code>; the landing steps scroll in a <pre> with no <code>
        for (const code of document.querySelectorAll('pre > code, pre.landing-step-code'))
            scrollers.observe(code);

        startSamples();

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

// The language and the database a reader picked in any sample, kept for every page. Storage can be
// unavailable or full, and then the choice lasts for the page.
const picked = {
    get lang() { return this.read('lang'); },
    set lang(value) { this.write('lang', value); },
    get db() { return this.read('db'); },
    set db(value) { this.write('db', value); },

    page: {},
    read(name) {
        try {
            return this.page[name] ?? localStorage.getItem(`sample-${name}`);
        } catch {
            return null;
        }
    },
    write(name, value) {
        this.page[name] = value;
        try {
            localStorage.setItem(`sample-${name}`, value);
        } catch { }
    }
};

// Samples are written by docs/samples/Generator/IncludeWriter.cs, see docs/README.md.
function startSamples() {
    // the landing demo switches its panes with radios and CSS: only its choice is kept here
    for (const [group, name] of [['demo-lang', 'lang'], ['demo-dialect', 'db']]) {
        const saved = document.getElementById(`${group}-${picked[name]}`);
        if (saved)
            saved.checked = true;

        for (const radio of document.querySelectorAll(`input[name="${group}"]`))
            radio.addEventListener('change', () => picked[name] = radio.id.substring(group.length + 1));
    }

    const samples = [...document.querySelectorAll('.sql-sample')]
        .filter(block => !block.closest('.demo-container'))
        .map(createSample);

    // other samples above may change their height: the one in use stays where it is
    function update(block) {
        const top = block.getBoundingClientRect().top;
        for (const sample of samples)
            sample.render();
        window.scrollBy({ top: block.getBoundingClientRect().top - top, behavior: 'instant' });
    }

    function createSample(block) {
        const panes = [...block.querySelectorAll(':scope > .sql-sample-pane')];
        const databases = new Map(panes.filter(p => p.dataset.db).map(p => [p.dataset.db, p.dataset.dbName]));
        const first = databases.keys().next().value;
        let showSql = false;

        const bar = document.createElement('div');
        bar.className = 'sql-sample-bar';
        bar.setAttribute('role', 'group');
        bar.setAttribute('aria-label', 'Sample view');

        const buttons = new Map([['cs', 'C#'], ['fsharp', 'F#'], ['sql', 'SQL']].map(([lang, text]) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = text;
            button.addEventListener('click', () => {
                showSql = lang === 'sql';
                if (!showSql)
                    picked.lang = lang;
                update(block);
            });
            bar.append(button);
            return [lang, button];
        }));

        let select;
        if (databases.size > 1) {
            select = document.createElement('select');
            select.setAttribute('aria-label', 'Database');
            for (const [id, name] of databases)
                select.add(new Option(name, id));
            select.addEventListener('change', () => {
                showSql = true;
                picked.db = select.value;
                update(block);
            });
        } else {
            select = document.createElement('span');
            select.textContent = databases.get(first);
        }
        select.className = 'sql-sample-db';
        bar.append(select);

        function render() {
            const lang = picked.lang === 'fsharp' ? 'fsharp' : 'cs';
            // a sample without the picked database shows its first one and leaves the choice alone
            const db = databases.has(picked.db) ? picked.db : first;

            for (const pane of panes) {
                const { lang: paneLang, db: paneDb, for: paneFor } = pane.dataset;
                pane.hidden = showSql
                    ? paneDb !== db || (paneFor && paneFor !== lang)
                    : paneLang !== lang;
            }

            for (const [id, button] of buttons)
                button.setAttribute('aria-pressed', id === (showSql ? 'sql' : lang));

            if (databases.size > 1)
                select.value = db;
        }

        render();
        block.prepend(bar);
        block.classList.add('ready');

        return { render };
    }
}
