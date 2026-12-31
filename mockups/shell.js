/* NetOdometer mockups: the one page that shows every mockup. Throwaway, not app code.
   The page itself follows the one used for the ReaderOne mockups.

   Nothing here ever loads another page. Tabs, the gallery and the preview all switch in place,
   so the page works in any browser panel, opened straight from the file.

   Each mockup lives in its own folder and adds itself with Mock.group(). A group is one tab.

   A tab of screens gives:
     size      [width, height] the app is drawn at
     card      optional: the narrowest a gallery card may get, in pixels (400 if left out)
     screens   [{ id, name, note, tries: [[label, action]], alt: { variant: { name, note } } }]
     create    function (host, opts): draws one copy of the app into host and returns a controller
                 show(id)    put this copy in the state that screen stands for
                 refresh()   the colours changed
                 act(name)   one of the screen's "try" buttons was pressed
                 escape()    Esc was pressed: return true if something inside closed
                 destroy()
               opts.live is true for the one copy you can click (the preview) and false for the
               still copies in the gallery. A live copy calls opts.onScreen(id, variant) when
               clicking inside it lands on another screen.

   A tab that is one long page gives mount(host) instead, returning { refresh, destroy }.

   Screen ids and group ids share one list, so every id must be different. */
(function () {
  'use strict';

  const groups = [];   // one per tab, in order
  const screens = {};  // id -> screen
  const order = [];    // every screen id, in the order Previous and Next walk them

  let bar, main;
  let started = false;
  let gi = 0;            // which tab
  let current = null;    // which screen, on a tab that has screens
  let variant = null;    // set by the live copy when a screen has more than one way in
  let mode = 'gallery';  // gallery or preview
  let view = '';         // what the page holds right now
  let live = null;       // the copy you can click
  let liveMaker = null;
  let stills = [];       // the still copies in the gallery, or the long page

  const NOTES_ROOM = 176; // kept free under the preview for the notes

  const store = {
    get: function (k) { try { return localStorage.getItem('netodometer-mockups-' + k); } catch (e) { return null; } },
    set: function (k, v) { try { localStorage.setItem('netodometer-mockups-' + k, v); } catch (e) { /* nothing to keep */ } }
  };

  function esc(s) {
    return String(s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; });
  }
  function pad(n) { return n < 10 ? '0' + n : String(n); }
  function each(root, sel, fn) { Array.prototype.forEach.call(root.querySelectorAll(sel), fn); }

  const ICON = {
    grid: '<path d="M4 4h6.5v6.5H4ZM13.5 4H20v6.5h-6.5ZM4 13.5h6.5V20H4ZM13.5 13.5H20V20h-6.5Z"/>',
    one: '<rect x="3" y="5" width="18" height="14" rx="1.5"/><path d="M3 9h18"/>',
    expand: '<path d="M14 4h6v6M20 4l-7 7M10 20H4v-6M4 20l7-7"/>',
    full: '<path d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/>',
    unfull: '<path d="M9 4v5H4M20 9h-5V4M15 20v-5h5M4 15h5v5"/>',
    prev: '<path d="M14.5 5l-7 7 7 7"/>',
    next: '<path d="M9.5 5l7 7-7 7"/>'
  };
  function icon(name, size) {
    return '<svg width="' + size + '" height="' + size + '" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"' +
      ' stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">' + ICON[name] + '</svg>';
  }

  const Mock = window.Mock = {
    theme: 'dark',
    lang: 'en',
    // The languages the app is drawn in. The notes around the screens stay in English.
    langs: [['en', 'English'], ['fr', 'Fran\u00e7ais'], ['es', 'Espa\u00f1ol']],
    group: function (def) {
      def.kind = def.mount ? 'board' : 'screens';
      def.screens = def.screens || [];
      const at = groups.push(def) - 1;
      def.screens.forEach(function (s) {
        s.gi = at;
        s.no = order.push(s.id);
        screens[s.id] = s;
      });
    },

    setTheme: function (theme) {
      Mock.theme = theme === 'light' ? 'light' : 'dark';
      store.set('theme', Mock.theme);
      refreshAll();
    },

    setLang: function (lang) {
      Mock.lang = Mock.langs.some(function (l) { return l[0] === lang; }) ? lang : 'en';
      store.set('lang', Mock.lang);
      refreshAll();
    },

    // The app's icon: a dark drum and an ivory one on a teal tile.
    mark: function () {
      return '<svg viewBox="0 0 64 64" aria-hidden="true" focusable="false">' +
        '<rect width="64" height="64" rx="14" fill="#17505A"/>' +
        '<rect x="9" y="10" width="21" height="44" fill="#06181C"/>' +
        '<rect x="14.5" y="21.5" width="10" height="21" rx="5" fill="none" stroke="#F3EFE2" stroke-width="4"/>' +
        '<rect x="34" y="10" width="21" height="44" fill="#F3EFE2"/>' +
        '<path d="M40.5 27.5l5.5-6h4v21h-4.6V28.2l-4.9 4.6Z" fill="#D26A12"/></svg>';
    },

    start: start
  };

  /* ---------- The bar ---------- */

  function buildBar() {
    bar.innerHTML =
      '<button type="button" class="sh-brand" data-sh="home" aria-label="NetOdometer mockups: back to the start">' +
        '<span class="sh-ico">' + Mock.mark() + '</span>' +
        '<span class="sh-wm" aria-hidden="true">NetOdometer</span><span class="sh-sub" aria-hidden="true">mockups</span>' +
      '</button>' +
      '<nav class="sh-groups" aria-label="Mockups">' +
        '<button type="button" class="sh-arrow" data-scroll="-1" aria-label="Earlier mockups">' + icon('prev', 15) + '</button>' +
        '<div class="sh-tabs">' + groups.map(function (g, i) {
          return '<button type="button" data-group="' + i + '">' + esc(g.name) +
            (g.screens.length ? '<small>' + g.screens.length + '</small>' : '') + '</button>';
        }).join('') + '</div>' +
        '<button type="button" class="sh-arrow" data-scroll="1" aria-label="Later mockups">' + icon('next', 15) + '</button>' +
      '</nav>' +
      '<div class="sh-tools">' +
        '<div class="sh-seg" role="group" aria-label="App colours">' +
          '<button type="button" data-theme-btn="dark">Dark</button>' +
          '<button type="button" data-theme-btn="light">Light</button>' +
        '</div>' +
        '<div class="sh-seg sh-lang" role="group" aria-label="App language">' + Mock.langs.map(function (l) {
          return '<button type="button" data-lang="' + l[0] + '" aria-label="' + l[1] + '" title="' + l[1] + '">' + l[0].toUpperCase() + '</button>';
        }).join('') + '</div>' +
        '<div class="sh-seg sh-mode" role="group" aria-label="View">' +
          '<button type="button" data-mode="gallery" aria-label="Gallery">' + icon('grid', 15) + '<span>Gallery</span></button>' +
          '<button type="button" data-mode="preview" aria-label="Preview">' + icon('one', 15) + '<span>Preview</span></button>' +
        '</div>' +
      '</div>';

    // A mouse wheel moves the tabs sideways when there are more than fit.
    const tabs = bar.querySelector('.sh-tabs');
    tabs.addEventListener('wheel', function (e) {
      if (e.ctrlKey || e.shiftKey || Math.abs(e.deltaX) >= Math.abs(e.deltaY)) return;
      const before = tabs.scrollLeft;
      tabs.scrollLeft += e.deltaY * (e.deltaMode === 1 ? 16 : 1);
      if (before !== tabs.scrollLeft) e.preventDefault();
    }, { passive: false });
    tabs.addEventListener('scroll', syncTabArrows);
  }

  function centre(strip, el) {
    if (strip && el) strip.scrollLeft = el.offsetLeft - (strip.clientWidth - el.offsetWidth) / 2;
  }

  function syncTabArrows() {
    const tabs = bar.querySelector('.sh-tabs');
    const end = tabs.scrollWidth - tabs.clientWidth;
    const arrows = bar.querySelectorAll('.sh-arrow');
    arrows[0].disabled = tabs.scrollLeft <= 1;
    arrows[1].disabled = tabs.scrollLeft >= end - 1;
    bar.querySelector('.sh-groups').classList.toggle('fits', end <= 1);
  }

  function syncBar() {
    const g = groups[gi];
    document.body.setAttribute('data-theme', Mock.theme);
    each(bar, '[data-group]', function (b) {
      if (Number(b.getAttribute('data-group')) === gi) b.setAttribute('aria-current', 'page');
      else b.removeAttribute('aria-current');
    });
    each(bar, '[data-theme-btn]', function (b) {
      b.setAttribute('aria-pressed', String(b.getAttribute('data-theme-btn') === Mock.theme));
    });
    each(bar, '[data-lang]', function (b) {
      b.setAttribute('aria-pressed', String(b.getAttribute('data-lang') === Mock.lang));
    });
    each(bar, '[data-mode]', function (b) {
      b.setAttribute('aria-pressed', String(b.getAttribute('data-mode') === mode));
    });
    bar.querySelector('.sh-mode').hidden = g.kind === 'board';
    centre(bar.querySelector('.sh-tabs'), bar.querySelector('[aria-current="page"]'));
    syncTabArrows();
    document.body.style.setProperty('--sh-top', bar.offsetHeight + 'px');
  }

  /* ---------- What the page holds ---------- */

  function clearMain() {
    stills.forEach(function (c) { if (c && c.destroy) c.destroy(); });
    stills = [];
    if (live && live.destroy) live.destroy();
    live = null;
    liveMaker = null;
    main.innerHTML = '';
    view = '';
  }

  // One broken mockup should not take the whole page down with it.
  function draw(host, make) {
    try { return make(); }
    catch (err) {
      host.innerHTML = '<p class="sh-broken">This mockup could not be drawn: ' + esc(err && err.message ? err.message : err) + '</p>';
      return null;
    }
  }

  function intro(g) {
    return '<div class="sh-intro"><h1>' + esc(g.name) + '</h1>' +
      (g.about ? '<p>' + esc(g.about) + '</p>' : '') +
      (g.status ? '<span class="sh-status' + (g.waiting ? ' is-waiting' : '') + '">' + esc(g.status) + '</span>' : '') +
      '</div>';
  }

  function showBoard(g) {
    if (view === 'board:' + gi) return;
    clearMain();
    view = 'board:' + gi;
    main.innerHTML = '<section class="sh-board">' + intro(g) + '<div class="sh-page" data-module></div></section>';
    const host = main.querySelector('.sh-page');
    stills.push(draw(host, function () { return g.mount(host); }));
    window.scrollTo(0, 0);
  }

  function showGallery(g) {
    clearMain();
    view = 'gallery';
    main.innerHTML = '<section class="sh-gallery">' + intro(g) +
      '<div class="sh-grid" style="--w:' + g.size[0] + ';--h:' + g.size[1] + ';--min:' + (g.card || 400) + 'px">' +
      g.screens.map(function (s) {
        return '<article class="sh-card" data-card="' + s.id + '">' +
          '<button type="button" class="sh-cap" data-open="' + s.id + '"><span>' + pad(s.no) + '</span>' + esc(s.name) + icon('expand', 16) + '</button>' +
          '<div class="sh-frame">' +
            '<div class="sh-host" data-module data-host="' + s.id + '" aria-hidden="true"></div>' +
            '<button type="button" class="sh-open" data-open="' + s.id + '" tabindex="-1" aria-hidden="true"></button>' +
          '</div></article>';
      }).join('') + '</div></section>';

    g.screens.forEach(function (s) {
      const host = main.querySelector('[data-host="' + s.id + '"]');
      host.inert = true; // a still copy: nothing inside can be clicked or tabbed to
      stills.push(draw(host, function () {
        const c = g.create(host, { live: false });
        c.show(s.id);
        return c;
      }));
    });

    fit();
    window.scrollTo(0, 0);
    const at = g.screens.map(function (s) { return s.id; }).indexOf(current);
    if (at > 0) main.querySelector('[data-card="' + current + '"]').scrollIntoView({ block: 'nearest' });
  }

  function showPreview(g, drive) {
    if (view !== 'preview' || liveMaker !== g.create) {
      clearMain();
      view = 'preview';
      main.innerHTML = '<section class="sh-preview">' +
        '<div class="sh-row">' +
          '<button type="button" class="sh-round" data-sh="prev" aria-label="Previous screen">' + icon('prev', 17) + '</button>' +
          '<div class="sh-strip"></div>' +
          '<button type="button" class="sh-round" data-sh="next" aria-label="Next screen">' + icon('next', 17) + '</button>' +
          '<span class="sh-pos"></span>' +
        '</div>' +
        '<div class="sh-fit" style="--w:' + g.size[0] + ';--h:' + g.size[1] + '"><div class="sh-frame"><div class="sh-host" data-module></div></div></div>' +
        '<div class="sh-notes" aria-live="polite"><h1></h1><p></p><div class="sh-tries"></div></div>' +
        '<p class="sh-keys"><kbd>&larr;</kbd> <kbd>&rarr;</kbd> previous and next screen. <kbd>Esc</kbd> back to the gallery.</p>' +
        '</section>';
      const host = main.querySelector('.sh-host');
      liveMaker = g.create;
      live = draw(host, function () { return g.create(host, { live: true, onScreen: onScreen }); });
      drive = true;
      window.scrollTo(0, 0);
    }
    fit();
    if (drive && live) live.show(current);
    syncPreview();
  }

  // The strip of screens, the position and the notes around the preview.
  function syncPreview() {
    const g = groups[gi];
    const s = screens[current];
    const strip = main.querySelector('.sh-strip');
    if (!strip) return;

    if (strip.getAttribute('data-gi') !== String(gi)) {
      strip.setAttribute('data-gi', gi);
      strip.innerHTML = g.screens.map(function (x, i) {
        return (g.flow && i ? '<i aria-hidden="true">' + icon('next', 12) + '</i>' : '') +
          '<button type="button" data-open="' + x.id + '"><span>' + pad(x.no) + '</span>' + esc(x.name) + '</button>';
      }).join('');
    }
    each(strip, 'button', function (b) {
      if (b.getAttribute('data-open') === current) b.setAttribute('aria-current', 'true');
      else b.removeAttribute('aria-current');
    });
    centre(strip, strip.querySelector('[aria-current]'));

    main.querySelector('.sh-pos').textContent = s.no + ' of ' + order.length;

    const v = (variant && s.alt && s.alt[variant]) || s;
    const notes = main.querySelector('.sh-notes');
    const key = current + '/' + (variant || '');
    if (notes.getAttribute('data-for') !== key) {
      notes.setAttribute('data-for', key);
      notes.querySelector('h1').textContent = v.name || s.name;
      notes.querySelector('p').textContent = v.note || '';
      const tries = notes.querySelector('.sh-tries');
      const had = tries.contains(document.activeElement);
      tries.innerHTML = (s.tries || []).map(function (item) {
        return '<button type="button" data-try="' + esc(item[1]) + '">' + esc(item[0]) + '</button>';
      }).join('');
      if (had && tries.firstChild) tries.firstChild.focus();
    }
    document.title = 'NetOdometer mockups: ' + (v.name || s.name);
  }

  // The app is drawn at its real size and scaled to fit.
  function fit() {
    if (!started) return;
    const g = groups[gi];
    document.body.style.setProperty('--sh-top', bar.offsetHeight + 'px');
    if (g.kind === 'board') return;
    if (mode === 'gallery') {
      const grid = main.querySelector('.sh-grid');
      const frame = main.querySelector('.sh-grid .sh-frame');
      if (grid && frame) grid.style.setProperty('--s', frame.clientWidth / g.size[0]);
    } else {
      const box = main.querySelector('.sh-fit');
      if (!box) return;
      const top = box.getBoundingClientRect().top + window.scrollY;
      const room = Math.max(300, window.innerHeight - top - NOTES_ROOM);
      box.style.setProperty('--s', Math.min(1, box.clientWidth / g.size[0], room / g.size[1]));
    }
  }

  function refreshAll() {
    if (!started) return;
    stills.forEach(function (c) { if (c && c.refresh) c.refresh(); });
    if (live && live.refresh) live.refresh();
    syncBar();
  }

  /* ---------- Moving around ---------- */

  function firstOf(i) { return groups[i].screens.length ? groups[i].screens[0].id : null; }

  function where() {
    return groups[gi].kind === 'board' || mode === 'gallery' ? groups[gi].id : current;
  }

  // Keeps the place in the address (so Back, Forward and Reload work) and for the next visit.
  function remember(push) {
    const at = where();
    store.set('at', at);
    if (location.hash === '#' + at) return;
    try { history[push ? 'pushState' : 'replaceState'](null, '', '#' + at); }
    catch (e) { /* some browser panels do not allow it: the page still works */ }
  }

  function locate(at) {
    if (screens[at]) {
      gi = screens[at].gi;
      current = at;
      mode = 'preview';
      return true;
    }
    for (let i = 0; i < groups.length; i++) {
      if (groups[i].id === at) {
        gi = i;
        current = firstOf(i);
        mode = 'gallery';
        return true;
      }
    }
    return false;
  }

  function render(drive, push) {
    const g = groups[gi];
    syncBar();
    if (g.kind === 'board') showBoard(g);
    else if (mode === 'gallery') showGallery(g);
    else showPreview(g, drive);
    if (g.kind === 'board' || mode === 'gallery') document.title = 'NetOdometer mockups: ' + g.name;
    remember(push);
  }

  function open(id) {
    if (!screens[id]) return;
    gi = screens[id].gi;
    current = id;
    variant = null;
    mode = 'preview';
    render(true, true);
  }

  function setGroup(i) {
    gi = (i + groups.length) % groups.length;
    if (!screens[current] || screens[current].gi !== gi) current = firstOf(gi);
    variant = null;
    render(true, true);
  }

  function setMode(m) {
    if (groups[gi].kind === 'board') return;
    mode = m === 'preview' ? 'preview' : 'gallery';
    variant = null;
    render(true, true);
  }

  function step(dir) {
    const at = order.indexOf(current);
    open(order[(at + dir + order.length) % order.length]);
  }

  // The live copy moved by itself: someone clicked inside the app.
  function onScreen(id, v) {
    if (!screens[id] || mode !== 'preview') return;
    if (id === current && (v || null) === variant) return;
    current = id;
    variant = v || null;
    gi = screens[id].gi;
    syncBar();
    syncPreview();
    remember(false);
  }

  /* ---------- Events ---------- */

  function onClick(e) {
    const b = e.target.closest('button');
    if (!b || b.closest('[data-module]')) return; // clicks inside a mockup belong to the mockup
    if (b.hasAttribute('data-group')) { setGroup(Number(b.getAttribute('data-group'))); return; }
    if (b.hasAttribute('data-open')) { open(b.getAttribute('data-open')); return; }
    if (b.hasAttribute('data-mode')) { setMode(b.getAttribute('data-mode')); return; }
    if (b.hasAttribute('data-theme-btn')) { Mock.setTheme(b.getAttribute('data-theme-btn')); return; }
    if (b.hasAttribute('data-lang')) { Mock.setLang(b.getAttribute('data-lang')); return; }
    if (b.hasAttribute('data-try')) { if (live && live.act) live.act(b.getAttribute('data-try')); return; }
    if (b.hasAttribute('data-scroll')) {
      const tabs = bar.querySelector('.sh-tabs');
      tabs.scrollBy({
        left: Number(b.getAttribute('data-scroll')) * Math.max(100, tabs.clientWidth * 0.75),
        behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth'
      });
      return;
    }
    switch (b.getAttribute('data-sh')) {
      case 'home': gi = 0; current = firstOf(0); variant = null; mode = 'gallery'; render(true, true); break;
      case 'prev': step(-1); break;
      case 'next': step(1); break;
    }
  }

  function onKey(e) {
    if (e.altKey || e.ctrlKey || e.metaKey) return;
    if (e.target.closest && e.target.closest('select, input, textarea')) return;
    const g = groups[gi];
    if (e.key === 'Escape') {
      if (g.kind === 'board' || mode !== 'preview') return;
      if (live && live.escape && live.escape()) return; // something inside the app closed instead
      setMode('gallery');
      return;
    }
    if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
    const dir = e.key === 'ArrowRight' ? 1 : -1;
    e.preventDefault();
    if (g.kind !== 'board' && mode === 'preview') step(dir);
    else setGroup(gi + dir);
  }

  function start() {
    if (started || !groups.length) return;
    bar = document.querySelector('.sh-bar');
    main = document.querySelector('.sh-main');

    // Optional, in the address: ?theme=light, ?lang=fr, and #phone or #p-limit to open on one place.
    const q = new URLSearchParams(location.search);
    const theme = q.get('theme') || store.get('theme');
    Mock.theme = theme === 'light' ? 'light' : 'dark';
    const lang = q.get('lang') || store.get('lang');
    Mock.lang = Mock.langs.some(function (l) { return l[0] === lang; }) ? lang : 'en';
    buildBar();
    if (!locate(location.hash.slice(1)) && !locate(store.get('at') || '')) locate(groups[0].id);
    started = true;
    render(true, false);

    document.addEventListener('click', onClick);
    document.addEventListener('keydown', onKey);
    window.addEventListener('resize', function () { syncBar(); fit(); });
    window.addEventListener('popstate', function () {
      if (locate(location.hash.slice(1))) { variant = null; render(true, false); }
    });
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(function () { syncBar(); fit(); });
  }

  // The mockup files after this one add their groups first, then the page starts.
  if (document.readyState === 'complete') setTimeout(start, 0);
  else {
    document.addEventListener('DOMContentLoaded', start);
    window.addEventListener('load', start);
  }
})();
