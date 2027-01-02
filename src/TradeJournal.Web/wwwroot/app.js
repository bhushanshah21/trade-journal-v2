window.tradeJournal = {
    timeZone: function () {
        try {
            return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
        } catch {
            return null;
        }
    },

    // Display choices kept in this browser only (docs/plans/ui-restyle.md): the theme (light, dark or device) and whether the
    // sidebar is collapsed to icons. Nothing here reaches the server.
    ui: {
        themeKey: 'tj-theme',
        navKey: 'tj-nav-collapsed',

        read: function (key) {
            try {
                return window.localStorage.getItem(key);
            } catch {
                return null;
            }
        },

        write: function (key, value) {
            try {
                window.localStorage.setItem(key, value);
            } catch { /* storage blocked: the choice lasts for this page only */ }
        },

        prefersDark: function () {
            return !!(window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches);
        },

        // The saved choices, with the theme resolved against the device for "device".
        state: function () {
            var mode = this.read(this.themeKey);
            if (mode !== 'light' && mode !== 'dark' && mode !== 'device') {
                mode = 'device';
            }

            var nav = this.read(this.navKey);
            return {
                mode: mode,
                dark: mode === 'dark' || (mode === 'device' && this.prefersDark()),
                navCollapsed: nav === null ? null : nav === 'true'
            };
        },

        setTheme: function (mode, dark) {
            this.write(this.themeKey, mode);
            this.apply(mode, dark);
        },

        // Keeps <html> in step with the theme the layout shows, for the browser's own controls and the first paint.
        apply: function (mode, dark) {
            var root = document.documentElement;
            root.setAttribute('data-theme', dark ? 'dark' : 'light');
            root.setAttribute('data-theme-mode', mode);
            root.style.colorScheme = dark ? 'dark' : 'light';
            var meta = document.querySelector('meta[name="theme-color"]:not([media])');
            if (meta) {
                meta.setAttribute('content', dark ? '#020617' : '#ffffff');
            }
        },

        // The error summary's links: scroll the field's part of the form into view and put the cursor in its first input.
        focusField: function (id) {
            var el = document.getElementById(id);
            if (!el) {
                return;
            }

            el.scrollIntoView({ block: 'center' });
            var input = el.querySelector('input:not([type=hidden]), textarea, [tabindex="0"], button');
            if (input) {
                input.focus({ preventScroll: true });
            }
        },

        setNavCollapsed: function (collapsed) {
            this.write(this.navKey, collapsed ? 'true' : 'false');
        }
    }
};
