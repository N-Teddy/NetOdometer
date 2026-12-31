/* NetOdometer mockups: the proposed dashboard, drawn for a computer, a phone or a TV.
   Throwaway, not app code.

   Nothing here reads real usage. Every figure is made up from the same recipe each time, so
   the drums, the bars and the lists always agree with each other, whatever period is shown.
   The made-up "today" is Friday 18 December 2026, 14:36: mid-month, so the month has days
   still to come.

   Every word on screen comes from ./text.js, in the language chosen in the bar at the top of
   the page or in the app's own Settings.

   The three tabs (../desktop, ../phone, ../tv) each call NetOdo.create() with their form and
   their screens. create() draws one copy of the app each time it is called, so the gallery can
   hold many still copies while the preview holds the one you can click. */
(function () {
  'use strict';

  const Mock = window.Mock;
  const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  const GB = 1e9;
  const TODAY = new Date(2026, 11, 18);
  const NOW_HOUR = 14;   // the hour now running
  const DAY_DONE = 0.62; // how much of a usual day's traffic has happened by 14:36

  /* ---------- Language ----------
     One language is in use at a time. Every way into a copy of the app (drawing it, a click,
     the clock) says which first, so two copies on the page can speak different languages. */

  const TEXT = window.NetOdoText;
  let LANG = 'en';
  let T = TEXT.en;
  function useLang(l) { LANG = TEXT[l] && TEXT[l].name ? l : 'en'; T = TEXT[LANG]; }
  function fill(text, with_) {
    return String(text).replace(/\{(\w+)\}/g, function (m, k) { return with_[k] !== undefined ? with_[k] : m; });
  }
  function raw(key) { return T[key] !== undefined ? T[key] : TEXT.en[key]; }
  function t(key) {
    const args = Array.prototype.slice.call(arguments, 1);
    return args.length ? fill(raw(key), args) : raw(key);
  }
  function cap(text) { return text.charAt(0).toUpperCase() + text.slice(1); }
  function num(text) { return T.dec === '.' ? text : String(text).replace('.', T.dec); }
  function pct(v) { return fill(T.pct, [v]); }
  function appName(name) {
    const at = LANG === 'fr' ? 0 : LANG === 'es' ? 1 : -1;
    return at >= 0 && TEXT.names[name] ? TEXT.names[name][at] : name;
  }

  /* ---------- The made-up devices ----------
     rate is GB on a usual day, week scales it by weekday (Sunday first), chance is how often
     the network is used at all, up is the share that is upload, limit is in GB.
     Apps: name, share of the traffic, share of that which is upload. */

  const DEVICES = {
    desk: {
      id: 'desk', word: 'programs', first: new Date(2026, 9, 21), speed: 1,
      nets: [
        { key: 'home', type: 'wifi', rate: 2.9, week: [1.3, 1, 1, 1, 1, 1.1, 1.5], up: 0.1, on: true, limit: 70 },
        { key: 'office', type: 'wifi', rate: 2.5, week: [0, 1, 1, 1, 1, 0.9, 0], up: 0.15 },
        { key: 'dock', type: 'wired', rate: 0.7, week: [0, 1, 1, 1, 1, 0.6, 0], up: 0.2 },
        { key: 'hotspot', type: 'mobile', rate: 0.6, chance: 0.3, up: 0.08, limit: 5 }
      ],
      apps: [
        ['Browser', 0.34, 0.07], ['Video calls', 0.17, 0.42], ['Game launcher', 0.13, 0.03], ['Cloud backup', 0.09, 0.86],
        ['Music', 0.06, 0.02], ['Mail', 0.045, 0.3], ['Chat', 0.035, 0.25], ['System updates', 0.03, 0.02],
        ['Code editor', 0.025, 0.35], ['Photo library', 0.02, 0.6], ['Remote desktop', 0.015, 0.3], ['Notes', 0.01, 0.4],
        ['Password manager', 0.005, 0.3], ['Calendar', 0.004, 0.3]
      ]
    },
    phone: {
      id: 'phone', word: 'apps', first: new Date(2026, 9, 2), speed: 0.55,
      nets: [
        { key: 'wifi', type: 'wifi', rate: 2.2, week: [1.3, 1, 1, 1, 1, 1.1, 1.4], up: 0.09, on: true },
        { key: 'mobile', type: 'mobile', rate: 0.9, up: 0.12, limit: 20 }
      ],
      apps: [
        ['Video', 0.31, 0.02], ['Browser', 0.19, 0.07], ['Social', 0.14, 0.12], ['Music', 0.09, 0.02], ['Maps', 0.06, 0.08],
        ['Photo backup', 0.055, 0.9], ['Messages', 0.045, 0.35], ['Podcasts', 0.035, 0.02], ['Mail', 0.025, 0.3],
        ['App store', 0.02, 0.02], ['Weather', 0.008, 0.1], ['Notes', 0.004, 0.4]
      ]
    },
    tv: {
      id: 'tv', word: 'apps', first: new Date(2026, 10, 9), speed: 1.7,
      nets: [
        { key: 'wifi', type: 'wifi', rate: 6.4, week: [1.5, 0.8, 0.8, 0.8, 0.9, 1.2, 1.6], up: 0.03, on: true, limit: 250 },
        { key: 'wired', type: 'wired', rate: 3.2, chance: 0.3, up: 0.03, noApps: true }
      ],
      apps: [
        ['Films and series', 0.52, 0.01], ['Live TV', 0.2, 0.01], ['Video clips', 0.13, 0.02], ['Music', 0.05, 0.01],
        ['Games', 0.045, 0.06], ['System updates', 0.03, 0.01], ['Screensaver', 0.01, 0.01]
      ]
    }
  };

  /* ---------- Small helpers ---------- */

  function esc(s) {
    return String(s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; });
  }
  function pad(n) { return n < 10 ? '0' + n : String(n); }
  function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }
  function dayNo(d) { return Math.round(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 864e5); }

  // A number from 0 to 1 that is always the same for the same two inputs.
  function rnd(a, b) {
    let h = Math.imul(a ^ 0x9E3779B9, 0x85EBCA6B) ^ Math.imul((b | 0) + 0x7F4A7C15, 0xC2B2AE35);
    h ^= h >>> 15; h = Math.imul(h, 0x2C1B3C6D);
    h ^= h >>> 12; h = Math.imul(h, 0x297A2D39);
    h ^= h >>> 15;
    return (h >>> 0) / 4294967296;
  }
  function seedOf(text) {
    let h = 2166136261;
    for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619);
    return h | 0;
  }
  function wave(seed, x) {
    const i = Math.floor(x), f = x - i, u = f * f * (3 - 2 * f);
    return rnd(seed, i) * (1 - u) + rnd(seed, i + 1) * u;
  }

  // Three figures, as the app writes sizes: 95.7 GB, 7.69 GB, 839 MB. The space never breaks.
  function three(v) { return num(v >= 99.95 ? v.toFixed(0) : v >= 9.995 ? v.toFixed(1) : v.toFixed(2)); }
  function size(bytes) {
    if (bytes >= 999.5e6) return three(bytes / 1e9) + '\u00a0' + T.units[0];
    if (bytes >= 999.5e3) return three(bytes / 1e6) + '\u00a0' + T.units[1];
    if (bytes >= 1e3) return three(bytes / 1e3) + '\u00a0' + T.units[2];
    return '0\u00a0' + T.units[1];
  }
  function speedText(bytes) {
    return bytes >= 999.5e3 ? three(bytes / 1e6) + '\u00a0' + T.units[1] + '/s' : three(Math.max(0, bytes) / 1e3) + '\u00a0' + T.units[2] + '/s';
  }
  function plain(v) { return String(Math.round(v * 100) / 100); }
  // A limit as it is written: 20 GB, 12,5 Go.
  function amount(gb) { return num(plain(gb)) + '\u00a0' + T.units[0]; }
  function axisText(bytes) {
    if (bytes >= 1e9) return num(plain(bytes / 1e9)) + '\u00a0' + T.units[0];
    if (bytes >= 1e6) return num(plain(bytes / 1e6)) + '\u00a0' + T.units[1];
    return num(plain(bytes / 1e3)) + '\u00a0' + T.units[2];
  }
  // The next round number up: 1, 2, 2.5 or 5 times a power of ten.
  function roundUp(v) {
    const p = Math.pow(10, Math.floor(Math.log10(v)));
    const m = v / p;
    return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 2.5 ? 2.5 : m <= 5 ? 5 : 10) * p;
  }

  /* ---------- Icons ---------- */

  const ICONS = {
    all: '<path d="M12 3.5l8.5 4.3-8.5 4.3-8.5-4.3Z"/><path d="M3.5 12l8.5 4.3 8.5-4.3M3.5 16.2l8.5 4.3 8.5-4.3"/>',
    wifi: '<path d="M2.6 9.4a13.6 13.6 0 0 1 18.8 0M5.9 12.8a9 9 0 0 1 12.2 0M9.1 16.1a4.5 4.5 0 0 1 5.8 0"/><circle cx="12" cy="19.3" r="1.1" fill="currentColor" stroke="none"/>',
    wired: '<rect x="4.5" y="4" width="15" height="10.5" rx="1.5"/><path d="M9 14.5v3h6v-3M12 17.5v3M8.8 7.5v2.2M12 7.5v2.2M15.2 7.5v2.2"/>',
    mobile: '<path d="M4.5 19.5v-2.5M9.5 19.5v-6.5M14.5 19.5v-10.5M19.5 19.5v-15"/>',
    prev: '<path d="M14.5 5.5L8 12l6.5 6.5"/>',
    next: '<path d="M9.5 5.5L16 12l-6.5 6.5"/>',
    back: '<path d="M8.5 7.5L4 12l4.5 4.5M4 12h10.5a5.5 5.5 0 0 1 5.5 5.5"/>',
    sliders: '<path d="M3.5 8h8.5M18 8h2.5M3.5 16h2.5M12 16h8.5"/><circle cx="15" cy="8" r="2.6"/><circle cx="9" cy="16" r="2.6"/>',
    bell: '<path d="M6.5 16.5V11a5.5 5.5 0 0 1 11 0v5.5l1.5 2h-14ZM10 20.5a2 2 0 0 0 4 0"/>',
    close: '<path d="M6 6l12 12M18 6L6 18"/>',
    minus: '<path d="M5.5 12h13"/>',
    plus: '<path d="M5.5 12h13M12 5.5v13"/>',
    check: '<path d="M5 12.5l4.5 4.5L19 7.5"/>'
  };
  function icon(name, px) {
    return '<svg class="ic" width="' + (px || 18) + '" height="' + (px || 18) + '" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"' +
      ' stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">' + ICONS[name] + '</svg>';
  }

  /* ---------- Traffic ---------- */

  const memo = {};

  // Download and upload of one network on one day.
  function dayTraffic(dev, net, d) {
    const i = dayNo(d);
    const key = dev.id + net.key + i + '/' + dayNo(dev.first);
    if (memo[key]) return memo[key];
    let out = [0, 0];
    if (i <= dayNo(TODAY) && i >= dayNo(dev.first)) {
      const s = seedOf(dev.id + net.key);
      if (!(net.chance && rnd(s, i * 7 + 1) > net.chance)) {
        let total = net.rate * (net.week ? net.week[d.getDay()] : 1) * (0.55 + rnd(s, i) * 0.9) * GB;
        if (rnd(s, i * 3 + 2) > 0.88) total *= 1.7; // now and then, a heavy day
        if (i === dayNo(TODAY)) total *= DAY_DONE;
        const up = total * net.up * (0.6 + rnd(s, i * 5 + 3) * 0.8);
        out = [total - up, up];
      }
    }
    return (memo[key] = out);
  }

  // Quiet nights, busy evenings.
  const HOURS = [0.2, 0.1, 0.08, 0.06, 0.06, 0.1, 0.3, 0.7, 1, 1.1, 1, 1, 1.2, 1.1, 1, 1, 1.1, 1.3, 1.6, 2, 2.2, 2, 1.4, 0.6];

  function hourTraffic(dev, net, d) {
    const day = dayTraffic(dev, net, d);
    const s = seedOf(dev.id + net.key + 'h');
    const i = dayNo(d);
    const last = i === dayNo(TODAY) ? NOW_HOUR : 23;
    const w = HOURS.map(function (x, h) { return h <= last ? x * (0.3 + rnd(s, i * 24 + h) * 1.4) : 0; });
    const sum = w.reduce(function (a, b) { return a + b; }, 0) || 1;
    return w.map(function (x) { return [day[0] * x / sum, day[1] * x / sum]; });
  }

  /* ---------- Periods ---------- */

  function periodOf(kind, d) {
    const y = d.getFullYear(), m = d.getMonth(), n = d.getDate();
    if (kind === 'day') return { kind: kind, start: new Date(y, m, n), end: new Date(y, m, n + 1) };
    if (kind === 'week') {
      const back = (d.getDay() + 6) % 7; // weeks start on Monday
      return { kind: kind, start: new Date(y, m, n - back), end: new Date(y, m, n - back + 7) };
    }
    if (kind === 'month') return { kind: kind, start: new Date(y, m, 1), end: new Date(y, m + 1, 1) };
    return { kind: kind, start: new Date(y, 0, 1), end: new Date(y + 1, 0, 1) };
  }
  function shifted(p, by) {
    const s = p.start;
    if (p.kind === 'day') return periodOf('day', new Date(s.getFullYear(), s.getMonth(), s.getDate() + by));
    if (p.kind === 'week') return periodOf('week', new Date(s.getFullYear(), s.getMonth(), s.getDate() + 7 * by));
    if (p.kind === 'month') return periodOf('month', new Date(s.getFullYear(), s.getMonth() + by, 1));
    return periodOf('year', new Date(s.getFullYear() + by, 0, 1));
  }
  function holds(p, d) { return d >= p.start && d < p.end; }
  function parts(d) {
    return { wd: T.days[d.getDay()], d: d.getDate(), month: T.months[d.getMonth()], mon: T.monthsShort[d.getMonth()], y: d.getFullYear() };
  }
  function weekParts(p) {
    const s = p.start, e = new Date(p.end.getFullYear(), p.end.getMonth(), p.end.getDate() - 1);
    return { d1: s.getDate(), mon1: T.monthsShort[s.getMonth()], d2: e.getDate(), mon2: T.monthsShort[e.getMonth()], y: e.getFullYear(), same: s.getMonth() === e.getMonth() };
  }
  function shortDay(d) { return fill(T.shortDay, parts(d)); }
  function longDate(d) { return fill(T.longDate, parts(d)); }

  // The period in the app's own words, as in the line under the drums.
  function describe(p) {
    if (holds(p, TODAY)) return T.now[p.kind];
    if (p.kind === 'day' && dayNo(p.start) === dayNo(TODAY) - 1) return T.yesterday;
    if (p.kind === 'week') return fill(T.whenWeek, weekParts(p));
    if (p.kind === 'month') return fill(T.whenMonth, parts(p.start));
    if (p.kind === 'year') return fill(T.whenYear, parts(p.start));
    return fill(T.whenDay, { 0: shortDay(p.start), y: p.start.getFullYear() });
  }

  // The period by its date, for the label between the two arrows.
  function title(p) {
    if (p.kind === 'day') return cap(fill(T.dayTitle, parts(p.start)));
    if (p.kind === 'week') { const w = weekParts(p); return fill(w.same ? T.weekSame : T.weekCross, w); }
    if (p.kind === 'month') return cap(fill(T.monthTitle, parts(p.start)));
    return String(p.start.getFullYear());
  }

  /* ---------- What a view shows ---------- */

  // One bar per hour, day or month.
  function barsOf(dev, key, p) {
    const id = 'bars' + LANG + dev.id + (key || '*') + p.kind + dayNo(p.start) + '/' + dayNo(dev.first);
    if (memo[id]) return memo[id];
    const nets = dev.nets.filter(function (n) { return !key || n.key === key; });
    const today = dayNo(TODAY);
    const out = [];
    function sumDay(d) {
      const t = [0, 0];
      nets.forEach(function (n) { const x = dayTraffic(dev, n, d); t[0] += x[0]; t[1] += x[1]; });
      return t;
    }
    if (p.kind === 'day') {
      const hours = nets.map(function (n) { return hourTraffic(dev, n, p.start); });
      const i = dayNo(p.start);
      for (let h = 0; h < 24; h++) {
        const t = [0, 0];
        hours.forEach(function (x) { t[0] += x[h][0]; t[1] += x[h][1]; });
        out.push({
          label: pad(h), full: fill(T.hourRange, [shortDay(p.start), pad(h), pad((h + 1) % 24)]),
          down: t[0], up: t[1], now: i === today && h === NOW_HOUR, future: i > today || (i === today && h > NOW_HOUR)
        });
      }
    } else if (p.kind === 'year') {
      const y = p.start.getFullYear();
      for (let m = 0; m < 12; m++) {
        const t = [0, 0];
        const days = new Date(y, m + 1, 0).getDate();
        for (let n = 1; n <= days; n++) { const x = sumDay(new Date(y, m, n)); t[0] += x[0]; t[1] += x[1]; }
        const first = new Date(y, m, 1);
        out.push({
          label: T.monthsShort[m], full: cap(fill(T.monthTitle, parts(first))), down: t[0], up: t[1], date: first, opens: 'month',
          now: y === TODAY.getFullYear() && m === TODAY.getMonth(), future: first > TODAY
        });
      }
    } else {
      for (let d = new Date(p.start); d < p.end; d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1)) {
        const t = sumDay(d);
        out.push({
          label: p.kind === 'week' ? fill(T.weekLabel, parts(d)) : String(d.getDate()), full: shortDay(d),
          down: t[0], up: t[1], date: d, opens: 'day', now: dayNo(d) === today, future: dayNo(d) > today
        });
      }
    }
    return (memo[id] = out);
  }

  function totalOf(bars) {
    const t = { down: 0, up: 0, total: 0 };
    bars.forEach(function (b) { t.down += b.down; t.up += b.up; });
    t.total = t.down + t.up;
    return t;
  }

  function appsOf(dev, key, p, base) {
    if (!dev.apps.length || base <= 0) return [];
    const s = seedOf(dev.id + (key || '*') + p.kind + dayNo(p.start));
    let rows = dev.apps.map(function (a, i) { return { name: a[0], w: a[1] * (0.65 + rnd(s, i) * 0.7), upShare: a[2] }; });
    const sum = rows.reduce(function (x, r) { return x + r.w; }, 0);
    rows = rows.map(function (r) {
      const total = base * 0.975 * r.w / sum;
      return { name: r.name, total: total, down: total * (1 - r.upShare), up: total * r.upShare };
    });
    rows.sort(function (a, b) { return b.total - a.total; });
    return rows.filter(function (r) { return r.total >= 1e5; });
  }

  /* ---------- The speed trace ---------- */

  const START = 1069; // the made-up second the trace ends on, picked for a trace with some shape to it

  function sampleAt(dev, t) {
    const down = Math.pow(wave(11, t / 7), 2.2) * 9e6 * (0.55 + wave(23, t / 2.3) * 0.9) * dev.speed;
    const up = (0.12 + wave(5, t / 5) * 0.5) * 6e5 * (0.5 + wave(9, t / 1.7)) * dev.speed;
    return [down, up];
  }

  const TRACE_W = 600, TRACE_H = 80;
  function trace(samples) {
    let peak = 1;
    samples.forEach(function (s) { peak = Math.max(peak, s[0], s[1]); });
    const top = roundUp(peak);
    const step = TRACE_W / (samples.length - 1);
    function line(which) {
      return samples.map(function (s, i) {
        return (i ? 'L' : 'M') + (i * step).toFixed(1) + ' ' + (TRACE_H - s[which] / top * (TRACE_H - 4)).toFixed(1);
      }).join('');
    }
    const down = line(0);
    return { top: top, down: down, area: down + 'L' + TRACE_W + ' ' + TRACE_H + 'L0 ' + TRACE_H + 'Z', up: line(1) };
  }

  /* ---------- The drums ---------- */

  const STRIP = '<b>0</b><b>1</b><b>2</b><b>3</b><b>4</b><b>5</b><b>6</b><b>7</b><b>8</b><b>9</b><b>0</b>';

  // Four drums for whole gigabytes at least, then three for the thousandths.
  // Only the last drum is ivory: it is the one that turns while data flows.
  function odoHtml(value) {
    const whole = Math.max(4, String(Math.floor(value)).length);
    let h = '<div class="odo" role="img" aria-label="' + num(value.toFixed(3)) + ' ' + T.units[0] + '">';
    for (let k = whole + 2; k >= 0; k--) {
      if (k === 2) h += '<i class="odo-pt"></i>';
      h += '<span class="drum' + (k === 0 ? ' drum-live' : k < 3 ? ' drum-part' : '') + '" data-k="' + k + '"><span class="strip">' + STRIP + '</span></span>';
    }
    return h + '<span class="odo-unit">' + T.units[0] + '</span></div>';
  }

  // A drum only moves while the one to its right passes from 9 to 0, as on a real one.
  function odoPaint(el, value) {
    const p = Math.round(value * 1e6) / 1e3; // in thousandths of a gigabyte
    Array.prototype.forEach.call(el.querySelectorAll('.drum'), function (drum) {
      const k = Number(drum.getAttribute('data-k'));
      const unit = Math.pow(10, k);
      const x = p / unit;
      const whole = Math.floor(x + 1e-9);
      const f = Math.max(0, x - whole);
      const turn = k === 0 ? f : Math.max(0, (f - (1 - 1 / unit)) * unit);
      drum.firstChild.style.transform = 'translateY(' + (-((whole % 10) + turn) * 100 / 11).toFixed(3) + '%)';
      drum.classList.toggle('is-dim', k > 3 && p < unit);
    });
  }

  /* ---------- The walkthrough ----------
     Four stops on the first open, each on a real part of the screen. at is the part it points
     to, side is where its card goes, and end lines the card up with the part's right edge. */

  // The version installed and the one on offer, and the size of its download for each kind of device.
  const VERSION = ['1.1.0', '1.2.0'];
  const DOWNLOAD = { desk: 64e6, phone: 31e6, tv: 31e6 };

  const TOUR = [
    { key: 'Total', at: { desk: '.total', phone: '.total', tv: '.total' }, side: { desk: 'below', phone: 'below', tv: 'below' } },
    { key: 'Nets', at: { desk: '.rail .nets', phone: '.cluster .nets', tv: '.tv-side .nets' }, side: { desk: 'right', phone: 'below', tv: 'right' } },
    { key: 'Period', at: { desk: '.cl-bar', phone: '.dock', tv: '.tv-period' }, side: { desk: 'below', phone: 'above', tv: 'below' }, end: { desk: true, tv: true } },
    { key: 'Chart', at: { desk: '.sec-chart', phone: '.sec-chart', tv: '.sec-chart .chart' }, side: { desk: 'below', phone: 'above', tv: 'above' }, end: { tv: true } }
  ];

  /* ---------- One copy of the app ---------- */

  function create(form, presets) {
    const dev0 = DEVICES[form];

    return function (host, opts) {
      const live = !!(opts && opts.live);
      const root = document.createElement('div');
      root.className = 'no-app form-' + form;
      if (form === 'tv') root.tabIndex = 0;
      host.appendChild(root);

      let st = null;          // what is on screen
      let limits = {};        // network key -> limit in GB
      let shown = 0;          // what the drums read at this moment
      let target = 0;
      let raf = 0;
      let tick = START;
      let extra = 0;          // bytes counted since this copy was shown
      let samples = [];
      let focusKey = null;
      let hover = null;       // the bar under the pointer
      const timer = live ? setInterval(second, 1000) : 0;

      for (let t0 = START - 59; t0 <= START; t0++) samples.push(sampleAt(dev0, t0));

      function fresh(preset) {
        limits = {};
        dev0.nets.forEach(function (n) { if (n.limit) limits[n.key] = n.limit; });
        const s = Object.assign({
          kind: 'month', at: TODAY, net: null, sel: null, allApps: false, sheet: null, draft: '', error: false,
          access: true, reading: false, startup: true, help: false, scroll: 0, focus: null, notice: false, toast: false,
          tour: null, lang: null, update: null, done: 42, checks: true, version: VERSION[0]
        }, preset || {});
        s.newer = !!s.update; // a newer version is out, whether or not the app may say so
        if (s.limits) Object.keys(s.limits).forEach(function (k) { if (s.limits[k] === null) delete limits[k]; else limits[k] = s.limits[k]; });
        if (s.sheet === 'limit' && !s.draft) s.draft = String(limits[s.net] || 50);
        return s;
      }

      // A screen can be pinned to one language. Otherwise it follows the page.
      function enter() { useLang((st && st.lang) || Mock.lang); }
      // A line that is worded differently on a computer, a phone and a TV.
      function tf(key) { const x = raw(key); return typeof x === 'object' ? x[form] : x; }
      function thing() { return T.dev[form]; }
      function netName(n) { return T.nets[n.key] || TEXT.en.nets[n.key]; }

      /* ----- Figures for the screen ----- */

      // Without usage access Android shows nothing from before, and no apps.
      function device() {
        return st.access === true ? dev0 : Object.assign({}, dev0, { first: TODAY, apps: [] });
      }
      function period() { return periodOf(st.kind, st.at); }
      function netOf(key) { return dev0.nets.filter(function (n) { return n.key === key; })[0] || null; }
      function connected() { return dev0.nets.filter(function (n) { return n.on; })[0]; }
      function canGoForward(p) { return !holds(p, TODAY) && p.start < TODAY; }
      // Live bytes can only be added where it is certain which network carried them.
      function liveScope(p) { return !st.reading && holds(p, TODAY) && (!st.net || st.net === connected().key); }

      function figures() {
        const dev = device();
        const p = period();
        const bars = st.reading ? [] : barsOf(dev, st.net, p);
        const total = totalOf(bars);
        const nets = dev.nets.map(function (n) {
          const sum = st.reading ? { down: 0, up: 0, total: 0 } : totalOf(barsOf(dev, n.key, p));
          const month = st.reading ? 0 : totalOf(barsOf(dev, n.key, periodOf('month', TODAY))).total;
          return { net: n, t: sum, month: month, limit: limits[n.key] || null };
        }).filter(function (r) { return r.t.total > 0 || r.net.key === st.net || r.net.on; });
        nets.sort(function (a, b) { return b.t.total - a.t.total; });
        const all = st.reading ? { down: 0, up: 0, total: 0 } : totalOf(barsOf(dev, null, p));
        const net = st.net ? netOf(st.net) : null;
        let appBase = total.total;
        if (!st.net) appBase = nets.reduce(function (x, r) { return x + (r.net.noApps ? 0 : r.t.total); }, 0);
        const apps = net && net.noApps ? [] : appsOf(dev, st.net, p, appBase);
        return { dev: dev, p: p, bars: bars, total: total, nets: nets, all: all, net: net, apps: apps };
      }

      function level(used, limitGb) { return used >= limitGb * GB ? 2 : used >= limitGb * GB * 0.8 ? 1 : 0; }

      /* ----- Pieces of the screen ----- */

      function stepper(v) {
        return '<div class="stepper">' +
          '<button type="button" class="step" data-act="earlier" aria-label="' + t('earlier') + '">' + icon('prev', 20) + '</button>' +
          '<span class="when">' + esc(title(v.p)) + '</span>' +
          '<button type="button" class="step" data-act="later" aria-label="' + t('later') + '"' + (canGoForward(v.p) ? '' : ' disabled') + '>' + icon('next', 20) + '</button>' +
          '</div>';
      }
      // On a TV the top row is shared with everything else, so the way back is said in two words.
      function backButton(v) {
        if (holds(v.p, TODAY)) return '';
        const to = T.now[v.p.kind];
        return '<button type="button" class="back" data-act="now">' + icon('back', 16) + esc(form === 'tv' ? cap(to) : t('backTo', to)) + '</button>';
      }
      function tabs(v) {
        return '<div class="tabs" role="radiogroup" aria-label="' + t('period') + '">' +
          ['day', 'week', 'month', 'year'].map(function (k) {
            return '<button type="button" role="radio" aria-checked="' + (v.p.kind === k) + '" data-act="kind" data-arg="' + k + '">' + t(k) + '</button>';
          }).join('') + '</div>';
      }

      function caption(v) {
        return '<p class="caption">' + esc(t('caption', describe(v.p), v.net ? netName(v.net) : t('allNets'))) + '</p>';
      }
      // The monthly limit of the chosen network, as a scale with its two warnings marked on it.
      function limitBlock(v) {
        if (!v.net) return '';
        const lim = limits[v.net.key];
        if (!lim) {
          return '<div class="limit limit-none"><button type="button" class="btn-line" data-act="limit" data-anchor="limit">' + icon('bell', 16) + t('setLimit') + '</button>' +
            '<span class="hint">' + t('warnHint') + '</span></div>';
        }
        const change = '<button type="button" class="btn-line" data-act="limit" data-anchor="limit">' + t('changeLimit') + '</button>';
        if (v.p.kind !== 'month') {
          return '<div class="limit limit-none">' + change + '<span class="hint">' + t('limitOther', amount(lim)) + '</span></div>';
        }
        const used = v.total.total, full = lim * GB;
        const lv = level(used, lim);
        const past = !holds(v.p, TODAY);
        const text = past ? (lv === 2 ? t('wentOver', size(used - full)) : t('stayed', size(full - used), amount(lim)))
          : lv === 2 ? t('over', size(used - full))
          : lv === 1 ? t('close', size(full - used), amount(lim))
          : t('left', size(full - used), amount(lim));
        return '<div class="limit lv' + lv + '">' +
          '<div class="gauge" role="img" aria-label="' + t('gaugeSays', pct(Math.round(used / full * 100))) + '">' +
            '<div class="g-track"><i class="g-fill" style="width:' + (Math.min(1, used / full) * 100).toFixed(1) + '%"></i></div>' +
            '<div class="g-ticks"></div>' +
            '<div class="g-scale"><span>0</span>' +
              '<span class="g-mark" style="left:80%">' + icon('bell', 13) + amount(lim * 0.8) + '</span>' +
              '<span class="g-end">' + icon('bell', 13) + '<b>' + amount(lim) + '</b></span></div>' +
          '</div>' +
          '<div class="limit-line"><p>' + text + '</p>' + change + '</div></div>';
      }

      function speedBlock() {
        const tr = trace(samples);
        const now = samples[samples.length - 1];
        return '<div class="speed">' +
          '<p class="sp-figs"><span><small><i class="sw sw-down"></i>' + t('down') + '</small><b data-live="dspeed">' + speedText(now[0]) + '</b></span>' +
            '<span><small><i class="sw sw-up"></i>' + t('up') + '</small><b data-live="uspeed">' + speedText(now[1]) + '</b></span></p>' +
          '<div class="sp-plot"><svg class="trace" viewBox="0 0 ' + TRACE_W + ' ' + TRACE_H + '" preserveAspectRatio="none" role="img" aria-label="' + t('speedSays') + '">' +
            '<path class="t-area" d="' + tr.area + '"/><path class="t-down" d="' + tr.down + '"/><path class="t-up" d="' + tr.up + '"/></svg>' +
            '<span class="sp-top" data-live="top">' + speedText(tr.top) + '</span></div>' +
          '<div class="sp-axis"><span>' + t('minuteAgo') + '</span><span class="sp-on"><i class="pulse"></i>' + esc(t('onNet', netName(connected()))) + '</span><span>' + t('rightNow') + '</span></div>' +
          '</div>';
      }

      // Download in one colour and upload in the other, here as everywhere else.
      function pairBar(down, up, top) {
        return '<span class="pair"><i class="p-down" style="width:' + (top ? down / top * 100 : 0).toFixed(1) + '%"></i>' +
          '<i class="p-up" style="width:' + (top ? up / top * 100 : 0).toFixed(1) + '%"></i></span>';
      }

      function netRows(v) {
        const top = v.nets.length ? v.nets[0].t.total : 0;
        function row(key, name, type, sum, r) {
          const on = (key || null) === (st.net || null);
          let lim = '';
          // The list tells where each limit stands now, so it stays quiet while an earlier period is on screen.
          if (r && r.limit && holds(v.p, TODAY)) {
            const lv = level(r.month, r.limit);
            lim = '<span class="net-limit lv' + lv + '"><i></i>' + (lv === 2
              ? t(form === 'phone' ? 'overShort' : 'overRow', amount(r.limit))
              : t('pctOf', pct(Math.round(r.month / (r.limit * GB) * 100)), amount(r.limit))) + '</span>';
          }
          return '<button type="button" class="net' + (on ? ' is-on' : '') + '" data-act="net" data-arg="' + (key || '') + '" aria-pressed="' + on + '">' +
            '<span class="net-ico">' + icon(type, 20) + '</span>' +
            '<span class="net-name">' + esc(name) + (r && r.net.on ? '<i class="pulse" title="' + t('connected') + '"></i>' : '') + '</span>' +
            '<span class="net-size">' + size(sum.total) + '</span>' +
            (key ? pairBar(sum.down, sum.up, top) : '') + lim + '</button>';
        }
        return row(null, t(form === 'phone' ? 'allNetsShort' : 'allNetsRow'), 'all', v.all, null) +
          v.nets.map(function (r) { return row(r.net.key, netName(r.net), r.net.type, r.t, r); }).join('');
      }

      function readout(v, i) {
        if (form === 'phone' || i === null || !v.bars[i]) {
          if (!v.total.total) return '';
          if (v.p.kind === 'year') return tf('hintMonth');
          if (v.p.kind !== 'day') return tf('hintDay');
          return '';
        }
        const b = v.bars[i];
        if (b.future) return t('toCome', esc(b.full));
        return '<b>' + esc(b.full) + '</b><span class="r-total">' + size(b.down + b.up) + '</span>' +
          '<span><i class="sw sw-down"></i>' + size(b.down) + '</span><span><i class="sw sw-up"></i>' + size(b.up) + '</span>';
      }

      function callout(v) {
        const b = form === 'phone' && st.sel !== null ? v.bars[st.sel] : null;
        if (!b) return '';
        return '<div class="callout ' + (st.sel < v.bars.length / 2 ? 'is-right' : 'is-left') + '"><b>' + esc(b.full) + '</b>' +
          (b.future ? '<span>' + t('toComeShort') + '</span>' : '<span class="c-total">' + size(b.down + b.up) + '</span>' +
            '<span><i class="sw sw-down"></i>' + size(b.down) + '</span><span><i class="sw sw-up"></i>' + size(b.up) + '</span>' +
            (b.opens ? '<button type="button" class="btn-solid" data-act="open" data-arg="' + st.sel + '">' + t(b.opens === 'day' ? 'seeHours' : 'seeDays') + '</button>' : '')) +
          '</div>';
      }

      function chartSection(v) {
        const heading = t(v.p.kind === 'day' ? 'byHour' : v.p.kind === 'year' ? 'byMonth' : 'byDay');
        const n = v.bars.length;
        let body;
        if (!v.total.total) {
          const when = describe(v.p);
          body = '<div class="chart chart-empty"><p>' + esc(st.reading ? t('reading', thing())
            : v.net ? t('notUsed', netName(v.net), when) : t('noUsage', when)) + '</p></div>';
        } else {
          let peak = 0;
          v.bars.forEach(function (b) { peak = Math.max(peak, b.down + b.up); });
          const stepSize = roundUp(peak / 5);
          const lines = Math.max(2, Math.ceil(peak / stepSize - 1e-9));
          const top = stepSize * lines;
          const ticks = [];
          for (let k = 1; k <= lines; k++) ticks.push(k);
          const most = { desk: 31, phone: 8, tv: 31 }[form];
          const every = Math.ceil(n / most);
          const keep = [];
          v.bars.forEach(function (b, i) { if (b.now || st.sel === i) keep.push(i); });
          const labelled = function (i) {
            if (keep.indexOf(i) >= 0) return true;
            if (i % every) return false;
            return !keep.some(function (k) { return Math.abs(k - i) < Math.ceil(every * 0.75); });
          };

          // One line to measure the bars against: the daily allowance if the network has a limit, else the average.
          let ref = '';
          const lim = v.net && limits[v.net.key];
          if (lim && v.p.kind === 'month') {
            const per = lim * GB / n;
            if (per < top) ref = '<div class="ref ref-limit" style="bottom:' + (per / top * 100).toFixed(1) + '%"><span>' + t('perDay', size(per), amount(lim)) + '</span></div>';
          } else if (v.p.kind !== 'day') {
            const used = v.bars.filter(function (b) { return !b.future && (b.down + b.up) > 0; });
            if (used.length > 1) {
              const avg = v.total.total / used.length;
              ref = '<div class="ref" style="bottom:' + (avg / top * 100).toFixed(1) + '%"><span>' + t(v.p.kind === 'year' ? 'avgMonth' : 'avgDay', size(avg)) + '</span></div>';
            }
          }

          body = '<div class="chart">' +
            '<div class="c-y" aria-hidden="true"><span style="bottom:0">0</span>' + ticks.map(function (k) {
              return '<span style="bottom:' + (k / lines * 100).toFixed(2) + '%">' + axisText(stepSize * k) + '</span>';
            }).join('') + '</div>' +
            '<div class="c-plot"><div class="c-grid" aria-hidden="true">' + ticks.map(function (k) { return '<i style="bottom:' + (k / lines * 100).toFixed(2) + '%"></i>'; }).join('') + ref + '</div>' +
            '<div class="c-cols">' + v.bars.map(function (b, i) {
              const sum = b.down + b.up;
              const cls = 'col' + (b.now ? ' is-now' : '') + (b.future ? ' is-future' : '') + (st.sel === i ? ' is-sel' : '');
              const inner = '<span class="rise"><span class="stack" style="height:' + (sum / top * 100).toFixed(2) + '%">' +
                '<i class="b-up" style="flex-grow:' + (b.up || 0).toFixed(0) + '"></i><i class="b-down" style="flex-grow:' + (b.down || 0).toFixed(0) + '"></i></span></span>' +
                '<span class="lab' + (labelled(i) ? '' : ' is-thin') + '">' + esc(b.label) + '</span>';
              const say = b.future ? esc(t('toComeSays', b.full)) : esc(b.full) + ': ' + size(sum);
              // Hours open nothing, so they are not buttons, except on a TV where the focus must be able to walk along them.
              return b.opens || form === 'tv'
                ? '<button type="button" class="' + cls + '" data-act="bar" data-arg="' + i + '" data-bar="' + i + '" aria-label="' + say + '"' + (b.future ? ' aria-disabled="true"' : '') + '>' + inner + '</button>'
                : '<span class="' + cls + '" data-bar="' + i + '" role="img" aria-label="' + say + '">' + inner + '</span>';
            }).join('') + '</div>' + callout(v) + '</div></div>';
        }
        let note = '';
        if (!st.reading && v.dev.first > v.p.start && v.dev.first < v.p.end) {
          note = '<p class="note">' + esc(t('recordsStart', longDate(v.dev.first))) + '</p>';
        }
        return '<section class="sec sec-chart">' +
          '<div class="sec-head"><h2>' + heading + '</h2><p class="readout" aria-live="polite">' + readout(v, st.sel) + '</p>' +
          '<p class="legend"><span><i class="sw sw-down"></i>' + t('download') + ' <b>' + size(v.total.down) + '</b></span><span><i class="sw sw-up"></i>' + t('upload') + ' <b>' + size(v.total.up) + '</b></span></p></div>' +
          body + note + '</section>';
      }

      function appRow(a, top) {
        const name = appName(a.name);
        return '<li class="app"><span class="tile" aria-hidden="true">' + esc(name.charAt(0)) + '</span>' +
          '<span class="app-name">' + esc(name) + '</span><span class="app-size">' + size(a.total) + '</span>' + pairBar(a.down, a.up, top) + '</li>';
      }

      function appsSection(v) {
        const words = T[dev0.word] || TEXT.en[dev0.word];
        const first = form === 'tv' ? 3 : 6;
        let body, more = '';
        if (!v.apps.length) {
          const why = st.reading ? ''
            : st.access !== true ? t('needAccess')
            : v.net && v.net.noApps ? t('wiredNoApps')
            : '';
          body = why ? '<p class="note">' + why + '</p>' : '';
        } else {
          const top = v.apps[0].total;
          const rows = st.allApps && form !== 'tv' ? v.apps : v.apps.slice(0, first);
          body = '<ol class="apps">' + rows.map(function (a) { return appRow(a, top); }).join('') + '</ol>';
          if (v.apps.length > first) {
            more = '<button type="button" class="btn-line" data-act="apps">' +
              (form === 'tv' ? fill(words.tv, [v.apps.length]) : st.allApps ? words.fewer : fill(words.all, [v.apps.length])) + '</button>';
          }
        }
        return '<section class="sec sec-apps"><div class="sec-head"><h2>' + words.head + '</h2>' + more + '</div>' + body + '</section>';
      }

      /* ----- Things that open over the screen ----- */

      function limitSheet(v) {
        const net = v.net;
        const has = !!limits[net.key];
        // A remote has no keyboard, so on a TV the amount only moves with the two buttons.
        const box = form === 'tv'
          ? '<output class="amount">' + esc(st.draft) + '</output>'
          : '<input class="amount" type="text" inputmode="decimal" value="' + esc(st.draft) + '" aria-label="' + t('amountSays') + '" data-f="amount">';
        return '<h2>' + esc(t('limitTitle', netName(net))) + '</h2>' +
          '<div class="amount-row">' +
            '<button type="button" class="round" data-act="less" aria-label="' + t('less') + '">' + icon('minus', 22) + '</button>' +
            '<label class="amount-box">' + box + '<span>' + T.units[0] + '</span></label>' +
            '<button type="button" class="round" data-act="more" aria-label="' + t('more') + '">' + icon('plus', 22) + '</button>' +
          '</div>' +
          (st.error ? '<p class="error" role="alert">' + t('amountError') + '</p>' : '') +
          '<p class="hint">' + icon('bell', 15) + t('notifyHint') + '</p>' +
          '<div class="actions"><button type="button" class="btn-solid" data-act="save">' + t('save') + '</button>' +
          (has ? '<button type="button" class="btn-line" data-act="remove">' + t('remove') + '</button>' : '') +
          '<button type="button" class="btn-line" data-act="close">' + t('cancel') + '</button></div>';
      }

      // Each language is written in its own words, so it can be found by someone who reads no other.
      function langChoice(cls) {
        return '<div class="tabs choice' + cls + '" role="radiogroup" aria-label="' + t('language') + '">' +
          TEXT.order.map(function (l) {
            return '<button type="button" role="radio" aria-checked="' + (l === LANG) + '" data-act="lang" data-arg="' + l + '" lang="' + l + '">' + TEXT[l].name + '</button>';
          }).join('') + '</div>';
      }

      function settingsSheet() {
        const about = (form === 'desk' ? [t('factDesk'), t('factRunning')] : [t('factDevice', thing()), t('factWifi')])
          .concat([t('factGb'), t('factHistory', thing())]);
        let rows;
        if (form === 'desk') {
          rows = '<button type="button" class="switch-row" role="switch" aria-checked="' + st.startup + '" data-act="startup">' +
            '<span>' + t('startup') + '</span><i class="switch"></i></button>';
        } else {
          rows = '<div class="switch-row is-plain"><span>' + t('usageAccess') + '</span>' + (st.access === true
            ? '<span class="ok">' + icon('check', 16) + t('allowed') + '</span>'
            : '<button type="button" class="btn-line" data-act="grant">' + t('allow') + '</button>') + '</div>';
        }
        rows += '<button type="button" class="switch-row has-hint" role="switch" aria-checked="' + st.checks + '" data-act="checks">' +
          '<span>' + t('checkUpdates') + '<small>' + t('checkHint') + '</small></span><i class="switch"></i></button>';
        // The app starts in the system's language. This row is for people who want another.
        rows += '<div class="set-row"><span>' + t('language') + '</span>' + langChoice('') + '</div>' +
          '<button type="button" class="btn-line set-tour" data-act="tour">' + t('tourAgain') + '</button>';
        return '<h2>' + t('settings') + '</h2><div class="set-main">' + rows + '</div>' +
          '<div class="set-facts"><h3>' + t('factsTitle') + '</h3><ul class="facts">' +
          about.map(function (x) { return '<li>' + x + '</li>'; }).join('') + '</ul>' +
          (form === 'tv' && st.update
            ? '<div class="set-update"><p><b>' + t('updTitle', VERSION[1]) + '</b>' + t('versionLine', st.version) + '</p>' +
              '<button type="button" class="btn-solid" data-act="update">' + t('updBtn') + '</button></div>'
            : '<p class="set-version">' + t('versionLine', st.version) + '</p>') + '</div>' +
          '<div class="actions"><button type="button" class="btn-solid" data-act="close">' + t('closeBtn') + '</button></div>';
      }

      function appsSheet(v) {
        const top = v.apps.length ? v.apps[0].total : 0;
        return '<h2>' + fill(T.apps.tv, [v.apps.length]) + '</h2><p class="hint">' + esc(title(v.p)) + '</p>' +
          '<ol class="apps apps-all">' + v.apps.map(function (a) { return appRow(a, top); }).join('') + '</ol>' +
          '<div class="actions"><button type="button" class="btn-solid" data-act="close">' + t('closeBtn') + '</button></div>';
      }

      // One stop of the walkthrough: a ring around the part it talks about, and a card beside it.
      function tourCard() {
        const stop = TOUR[st.tour];
        const last = st.tour === TOUR.length - 1;
        return '<div class="tour-block"></div><i class="tour-hole"></i>' +
          '<div class="tour-card" role="dialog" aria-modal="true" aria-label="' + t('tourSays') + '">' +
          '<h2>' + t('tour' + stop.key + 'Title') + '</h2>' +
          '<p>' + esc(stop.key === 'Total' ? t('tourTotal', thing()) : tf('tour' + stop.key)) + '</p>' +
          (last ? '<p class="hint">' + t('tourEnd') + '</p>' : '') +
          '<div class="tour-foot"><span class="tour-dots" role="img" aria-label="' + t('tourStep', st.tour + 1, TOUR.length) + '">' +
            TOUR.map(function (x, i) { return '<i' + (i <= st.tour ? ' class="is-on"' : '') + '></i>'; }).join('') + '</span>' +
          (last ? '' : '<button type="button" class="btn-line" data-act="tourskip">' + t('skip') + '</button>') +
          '<button type="button" class="btn-solid" data-act="tournext">' + t(last ? 'done' : 'next') + '</button></div></div>';
      }

      function layer(v) {
        if (st.sheet) {
          const body = st.sheet === 'limit' ? limitSheet(v) : st.sheet === 'apps' ? appsSheet(v) : st.sheet === 'update' ? updateSheet() : settingsSheet();
          const says = st.sheet === 'limit' ? t('limitTitle', netName(v.net)) : st.sheet === 'apps' ? T.apps.head : st.sheet === 'update' ? t('updTitle', VERSION[1]) : t('settings');
          return '<div class="scrim" data-act="close"></div>' +
            '<div class="pop pop-' + st.sheet + '" role="dialog" aria-modal="true" aria-label="' + esc(says) + '">' +
            (form === 'phone' ? '<i class="grab"></i>' : '') + body + '</div>';
        }
        return st.tour !== null ? tourCard() : '';
      }

      // The first open on Android: one thing to do, said in three steps, before any figures.
      function accessScreen() {
        const adb = form === 'tv'
          ? '<div class="adb"><p>' + t('adb') + '</p>' +
            '<code>adb shell appops set io.github.n_teddy.netodometer GET_USAGE_STATS allow</code></div>'
          : '<button type="button" class="btn-line" data-act="help" aria-expanded="' + st.help + '">' + t('greyed') + '</button>' +
            (st.help ? '<p class="help">' + t('greyedHelp') + '</p>' : '');
        // The language comes first: this screen asks for something, and has to be understood to be answered.
        return '<div class="access">' + langChoice(' a-lang') +
          '<div class="a-mark">' + Mock.mark() + '</div>' +
          '<h1>' + esc(t('accessTitle', thing())) + '</h1>' +
          '<p class="a-why">' + esc(t('accessWhy', thing())) + '</p>' +
          '<ol class="a-steps">' + raw('accessSteps').map(function (x) { return '<li>' + x + '</li>'; }).join('') + '</ol>' +
          '<div class="a-row" aria-hidden="true"><span class="a-ico">' + Mock.mark() + '</span><span><b>NetOdometer</b><small>' + t('accessPermit') + '</small></span><i class="switch is-on"></i></div>' +
          '<div class="a-actions"><button type="button" class="btn-solid" data-act="grant" data-f="grant">' + t('openSettings') + '</button>' +
          '<button type="button" class="btn-line" data-act="skip" data-f="skip">' + t('notNow') + '</button></div>' +
          '<p class="a-foot">' + t('accessFoot') + '</p>' + adb + '</div>';
      }

      function accessBanner() {
        if (st.access === true) return '';
        return '<div class="banner"><p>' + t('banner') + '</p>' +
          '<button type="button" class="btn-solid" data-act="grant">' + t('bannerBtn') + '</button></div>';
      }

      // A new version: said once, with one button. Nothing is downloaded until it is pressed.
      function updateText() {
        const big = size(DOWNLOAD[form]);
        return st.update === 'busy' ? t('updBusy', pct(st.done), big) : st.update === 'installing' ? t('updInstalling')
          : st.update === 'failed' ? t('updFailed') : t('updText', VERSION[0], big);
      }
      function updateCard() {
        if (!st.update) return '';
        const working = st.update === 'busy' || st.update === 'installing';
        return '<div class="banner update" role="status"><p><b>' + t('updTitle', VERSION[1]) + '</b><span data-upd="text">' + esc(updateText()) + '</span></p>' +
          (working ? '<i class="upd-bar"><i style="width:' + (st.update === 'installing' ? 100 : st.done) + '%"></i></i>'
            : '<button type="button" class="' + (form === 'desk' ? 'btn-line' : 'btn-solid') + '" data-act="update">' + t(st.update === 'failed' ? 'updRetry' : 'updBtn') + '</button>') + '</div>';
      }
      // What a phone shows above its chart.
      function banner() { return updateCard() + accessBanner(); }
      // A TV has no height to spare above the chart. There the offer is a card over the screen,
      // and after Not now a line in Settings, marked by a dot on the Settings button.
      function updateSheet() {
        const working = st.update === 'busy' || st.update === 'installing';
        return '<h2>' + t('updTitle', VERSION[1]) + '</h2><p class="upd-say" data-upd="text">' + esc(updateText()) + '</p>' +
          (working ? '<i class="upd-bar"><i style="width:' + (st.update === 'installing' ? 100 : st.done) + '%"></i></i>' : '') +
          '<div class="actions">' + (working ? '' : '<button type="button" class="btn-solid" data-act="update">' + t(st.update === 'failed' ? 'updRetry' : 'updBtn') + '</button>') +
          '<button type="button" class="btn-line" data-act="close">' + t(working ? 'closeBtn' : 'notNow') + '</button></div>';
      }

      // The warning Android shows when a limit is nearly used, in the app's own wording.
      function notice(v) {
        if (!st.notice || !v.net || !limits[v.net.key]) return '';
        const used = totalOf(barsOf(v.dev, v.net.key, periodOf('month', TODAY))).total;
        return '<div class="notice" role="status"><span class="n-ico">' + Mock.mark() + '</span><span><small>' + t('alertFrom') + '</small>' +
          '<b>' + esc(t('alertTitle', netName(v.net), pct(80))) + '</b>' + esc(t('alertText', size(used), size(limits[v.net.key] * GB))) + '</span></div>';
      }

      /* ----- The three layouts ----- */

      function desk(v) {
        return '<div class="win-bar"><span class="win-ico">' + Mock.mark() + '</span><span>NetOdometer</span>' +
            '<span class="win-btns" aria-hidden="true"><i class="w-min"></i><i class="w-max"></i><i class="w-x"></i></span></div>' +
          '<div class="desk">' +
            '<aside class="rail"><h2>' + t('networks') + '</h2><div class="nets">' + netRows(v) + '</div>' + updateCard() +
              '<div class="rail-foot"><p>' + esc(t('figuresCover', thing())) + '</p>' +
              '<button type="button" class="btn-ghost" data-act="settings" data-anchor="settings">' + icon('sliders', 18) + t('settings') + '</button></div></aside>' +
            '<div class="desk-main">' +
              '<header class="cluster"><div class="cl-bar">' + stepper(v) + backButton(v) + '<span class="grow"></span>' + tabs(v) + '</div>' +
                '<div class="cl-gauges"><div class="total">' + odoHtml(target) + caption(v) + limitBlock(v) + '</div>' + speedBlock() + '</div></header>' +
              '<div class="page">' + chartSection(v) + appsSection(v) + '</div>' +
            '</div>' +
          '</div><div class="layer">' + layer(v) + '</div>';
      }

      function statusBar() {
        return '<div class="p-status" aria-hidden="true"><span>14:36</span><span class="p-sys">' + icon('wifi', 15) + icon('mobile', 15) + '<i class="batt"></i></span></div>';
      }

      function phone(v) {
        if (st.access === 'ask') return statusBar() + accessScreen() + '<div class="p-nav is-panel" aria-hidden="true"><i></i></div>';
        return statusBar() +
          '<div class="scroll">' +
            '<header class="cluster"><div class="p-top"><span class="p-brand">' + Mock.mark() + 'NetOdometer</span>' +
              '<button type="button" class="step" data-act="settings" aria-label="' + t('settings') + '">' + icon('sliders', 20) + '</button></div>' +
              '<div class="nets">' + netRows(v) + '</div>' +
              '<div class="total">' + odoHtml(target) + caption(v) + limitBlock(v) + '</div>' + speedBlock() + '</header>' +
            '<div class="page">' + banner() + chartSection(v) + appsSection(v) + '<p class="foot">' + esc(t('figuresCover', thing())) + '</p></div>' +
          '</div>' +
          '<div class="dock">' + backButton(v) + stepper(v) + tabs(v) + '</div>' +
          '<div class="p-nav" aria-hidden="true"><i></i></div>' +
          notice(v) +
          (st.toast ? '<div class="toast" role="status">' + t('accessOn') + '</div>' : '') +
          '<div class="layer">' + layer(v) + '</div>';
      }

      // On a TV the limit sits under the list of networks, where there is room for it, so the
      // chart keeps the same height whichever network is chosen.
      function tv(v) {
        if (st.access === 'ask') return accessScreen();
        return '<header class="cluster"><div class="tv-top"><span class="tv-brand">' + Mock.mark() + '</span>' +
              '<div class="tv-period">' + tabs(v) + '<span class="grow"></span>' + backButton(v) + stepper(v) + '</div>' +
              '<button type="button" class="step tv-set' + (st.update ? ' has-dot' : '') + '" data-act="settings" aria-label="' + t('settings') + (st.update ? ', ' + t('updTitle', VERSION[1]) : '') + '">' + icon('sliders', 26) + '</button></div>' +
            '<div class="cl-gauges"><div class="total">' + odoHtml(target) + caption(v) + '</div>' + speedBlock() + '</div></header>' +
          '<div class="tv-body"><aside class="tv-side"><h2>' + t('networks') + '</h2><div class="nets">' + netRows(v) + '</div>' + limitBlock(v) + '</aside>' +
            // Without usage access there are no apps to list, so the request takes their row and the chart keeps its height.
            '<div class="tv-main">' + chartSection(v) + (st.access === true ? appsSection(v) : accessBanner()) + '</div></div>' +
          '<div class="layer">' + layer(v) + '</div>';
      }

      /* ----- Drawing ----- */

      function keyOf(el) {
        return el.getAttribute('data-f') || [el.getAttribute('data-act'), el.getAttribute('data-arg')].join(':');
      }
      function byKey(key) {
        const all = root.querySelectorAll('[data-f], [data-act]');
        for (let i = 0; i < all.length; i++) if (keyOf(all[i]) === key && !all[i].disabled && !all[i].classList.contains('scrim')) return all[i];
        return null;
      }

      function render(jump) {
        enter();
        const had = root.contains(document.activeElement) && document.activeElement !== root;
        hover = null;
        const scroller = root.querySelector('.scroll, .page');
        const scrollTop = jump ? st.scroll : scroller ? scroller.scrollTop : 0;
        const v = figures();
        target = Math.round((v.total.total + (liveScope(v.p) ? extra : 0)) / GB * 1000) / 1000;

        const touring = st.tour !== null && !st.sheet && st.access !== 'ask';
        root.setAttribute('data-theme', Mock.theme);
        root.setAttribute('lang', LANG);
        root.classList.toggle('has-sheet', !!st.sheet);
        root.classList.toggle('has-tour', touring);
        root.innerHTML = form === 'desk' ? desk(v) : form === 'phone' ? phone(v) : tv(v);

        const now = root.querySelector('.scroll, .page');
        if (now) now.scrollTop = scrollTop;
        place();
        placeTour();

        const odo = root.querySelector('.odo');
        if (odo) {
          if (jump || !live || reducedMotion) { shown = target; odoPaint(odo, shown); }
          else { odoPaint(odo, shown); roll(); }
        }

        // The focus goes back to where it was, or into the card that just opened. In a still copy,
        // and before anything is pressed in the preview, a TV shows its ring where the remote would start.
        let to = (focusKey && byKey(focusKey)) || null;
        const pop = root.querySelector('.pop, .tour-card');
        if (pop && !(to && pop.contains(to))) to = form === 'tv' ? firstFocus() : pop.querySelector('.amount, [data-act="tournext"], button');
        if (!to && form === 'tv') to = firstFocus();
        if (to && had) to.focus({ preventScroll: true });
        else if (to && form === 'tv') {
          to.classList.add('is-focus');
          if (to.hasAttribute('data-bar')) read(Number(to.getAttribute('data-bar')));
        }
      }

      function firstFocus() {
        if (st.sheet === 'update') return root.querySelector('.pop [data-act="update"], .pop [data-act="close"]');
        if (st.sheet) return root.querySelector('.pop [data-act="more"], .pop [data-act="close"]');
        if (st.access === 'ask') return byKey('grant');
        if (st.tour !== null) return byKey('tournext:');
        return byKey('kind:' + st.kind);
      }

      // Where a part of this copy is, in its own pixels. The page shows the app scaled down.
      function boxOf(el) {
        const box = root.getBoundingClientRect();
        const k = root.offsetWidth / (box.width || 1);
        const r = el.getBoundingClientRect();
        return { left: (r.left - box.left) * k, top: (r.top - box.top) * k, right: (r.right - box.left) * k, bottom: (r.bottom - box.top) * k };
      }

      // A card opens next to the button that asked for it, as on a computer. Phones and TVs use a sheet.
      function place() {
        const pop = root.querySelector('.pop');
        if (!pop || form !== 'desk') return;
        const anchor = root.querySelector('[data-anchor="' + st.sheet + '"]');
        if (!anchor) return;
        const a = boxOf(anchor);
        const left = clamp(a.left, 12, root.offsetWidth - pop.offsetWidth - 12);
        const top = clamp(st.sheet === 'settings' ? a.top - pop.offsetHeight - 10 : a.bottom + 10, 44, root.offsetHeight - pop.offsetHeight - 12);
        pop.style.left = left + 'px';
        pop.style.top = top + 'px';
      }

      function placeTour() {
        const card = root.querySelector('.tour-card');
        if (!card) return;
        const stop = TOUR[st.tour];
        const hole = root.querySelector('.tour-hole');
        const part = root.querySelector(stop.at[form]);
        const W = root.offsetWidth, H = root.offsetHeight;
        const edge = { desk: 16, phone: 16, tv: 48 }[form];
        const gap = form === 'tv' ? 22 : 14;
        const pad = form === 'tv' ? 14 : 8;
        const cw = card.offsetWidth, ch = card.offsetHeight;
        if (!part) { hole.hidden = true; card.style.left = (W - cw) / 2 + 'px'; card.style.top = (H - ch) / 2 + 'px'; return; }

        // On a phone the page slides so the part and its card are both in view.
        const scroller = root.querySelector('.scroll');
        if (scroller && scroller.contains(part)) {
          scroller.scrollTop = 0;
          if (stop.side.phone === 'above') scroller.scrollTop = Math.max(0, boxOf(part).top - (34 + edge + ch + gap + pad));
        }
        const r = boxOf(part);
        const x1 = Math.max(4, r.left - pad), y1 = Math.max(4, r.top - pad);
        const x2 = Math.min(W - 4, r.right + pad), y2 = Math.min(H - 4, r.bottom + pad);
        hole.style.left = x1 + 'px';
        hole.style.top = y1 + 'px';
        hole.style.width = (x2 - x1) + 'px';
        hole.style.height = (y2 - y1) + 'px';

        const side = stop.side[form];
        let left = side === 'right' ? x2 + gap : stop.end && stop.end[form] ? x2 - cw : x1;
        let top = side === 'right' ? y1 : side === 'above' ? y1 - gap - ch : y2 + gap;
        left = clamp(left, edge, W - cw - edge);
        top = clamp(top, edge, H - ch - edge);
        card.style.left = left + 'px';
        card.style.top = top + 'px';
      }

      // Small steps glide for a second, as data flows. Big jumps spin and settle.
      function roll() {
        cancelAnimationFrame(raf);
        const from = shown, to = target;
        if (from === to) return;
        const long = Math.abs(to - from) >= 0.05;
        const time = long ? 1100 : 950;
        let start = 0;
        raf = requestAnimationFrame(function frame(now) {
          start = start || now;
          const k = Math.min(1, (now - start) / time);
          shown = from + (to - from) * (long ? 1 - Math.pow(1 - k, 3) : k);
          const odo = root.querySelector('.odo');
          if (!odo) return;
          odoPaint(odo, shown);
          if (k < 1) raf = requestAnimationFrame(frame);
        });
      }

      // Once a second, in the copy you can click: a new speed sample, and the drums move on.
      function second() {
        if (!st || !root.isConnected) return;
        enter();
        tick++;
        const s = sampleAt(dev0, tick);
        samples.push(s);
        samples.shift();
        extra += s[0] + s[1];
        if (st.update === 'busy' || st.update === 'installing') {
          if (st.update === 'installing') {
            st.update = null; st.newer = false; st.version = VERSION[1];
            if (st.sheet === 'update') { st.sheet = null; focusKey = 'kind:' + st.kind; }
            render(false);
          }
          else if (st.done >= 100) { st.update = 'installing'; render(false); }
          else {
            st.done = Math.min(100, st.done + 17);
            const line = root.querySelector('[data-upd="text"]'), bar = root.querySelector('.upd-bar i');
            if (line) line.textContent = updateText();
            if (bar) bar.style.width = st.done + '%';
          }
        }
        const sp = root.querySelector('.speed');
        if (sp) {
          const tr = trace(samples);
          sp.querySelector('.t-area').setAttribute('d', tr.area);
          sp.querySelector('.t-down').setAttribute('d', tr.down);
          sp.querySelector('.t-up').setAttribute('d', tr.up);
          sp.querySelector('[data-live="top"]').textContent = speedText(tr.top);
          sp.querySelector('[data-live="dspeed"]').textContent = speedText(s[0]);
          sp.querySelector('[data-live="uspeed"]').textContent = speedText(s[1]);
        }
        const p = period();
        if (!liveScope(p) || reducedMotion) return;
        const total = totalOf(barsOf(device(), st.net, p)).total;
        target = Math.round((total + extra) / GB * 1000) / 1000;
        roll();
      }

      /* ----- What the buttons do ----- */

      function readDraft() {
        const input = root.querySelector('input.amount');
        if (input) st.draft = input.value;
        const n = parseFloat(String(st.draft).replace(',', '.'));
        return isFinite(n) && n > 0 ? n : null;
      }

      function run(act, arg) {
        enter();
        const v = figures();
        const p = v.p;
        switch (act) {
          case 'earlier': st.at = shifted(p, -1).start; st.sel = null; st.allApps = false; break;
          case 'later':
            if (!canGoForward(p)) return;
            st.at = shifted(p, 1).start; st.sel = null; st.allApps = false;
            // At the present this button switches off, which would strand a remote with nothing focused.
            if (!canGoForward(periodOf(st.kind, st.at))) focusKey = 'earlier:';
            break;
          case 'now': st.at = TODAY; st.sel = null; focusKey = 'kind:' + st.kind; break;
          case 'kind': st.at = holds(p, TODAY) ? TODAY : p.start; st.kind = arg; st.sel = null; st.allApps = false; break;
          case 'net': st.net = arg || null; st.allApps = false; st.sel = null; break;
          case 'bar': {
            const b = v.bars[Number(arg)];
            if (!b) return;
            // A finger has no hover, so on a phone the first tap reads the bar and the second opens it.
            if (form === 'phone' && st.sel !== Number(arg)) { st.sel = Number(arg); break; }
            if (!b.opens || b.future) { st.sel = Number(arg); break; }
            st.kind = b.opens; st.at = b.date; st.sel = null; st.allApps = false; focusKey = 'kind:' + st.kind;
            break;
          }
          case 'open': {
            const b = v.bars[Number(arg)];
            if (!b || !b.opens) return;
            st.kind = b.opens; st.at = b.date; st.sel = null; st.allApps = false;
            break;
          }
          case 'apps': if (form === 'tv') st.sheet = 'apps'; else st.allApps = !st.allApps; break;
          case 'limit': st.sheet = 'limit'; st.error = false; st.draft = String(limits[st.net] || 50); break;
          case 'less': case 'more': {
            const n = readDraft() || 0;
            const by = act === 'more' ? 5 : -5;
            st.draft = plain(Math.max(1, by > 0 ? Math.floor(n / 5 + 1e-9) * 5 + by : Math.ceil(n / 5 - 1e-9) * 5 + by));
            st.error = false;
            break;
          }
          case 'save': {
            const n = readDraft();
            if (n === null) { st.error = true; break; }
            limits[st.net] = n; st.sheet = null; focusKey = 'limit:';
            break;
          }
          case 'remove': delete limits[st.net]; st.sheet = null; focusKey = 'limit:'; break;
          case 'settings': st.sheet = 'settings'; break;
          case 'startup': st.startup = !st.startup; break;
          // Switched off, the offer goes away. A download that has started is left to finish.
          case 'checks':
            st.checks = !st.checks;
            if (!st.checks && (st.update === 'offer' || st.update === 'failed')) st.update = null;
            if (st.checks && st.newer && !st.update) st.update = 'offer';
            break;
          case 'update':
            if (st.update !== 'offer' && st.update !== 'failed') return;
            st.update = 'busy'; st.done = live ? 0 : 42;
            // On a TV the card stays up to show the download, with the ring on Close.
            if (form === 'tv') { st.sheet = 'update'; focusKey = 'close:'; }
            break;
          case 'updatefail': if (!st.update) return; st.update = 'failed'; focusKey = 'update:'; if (form === 'tv') st.sheet = 'update'; break;
          case 'close': if (st.sheet) focusKey = (st.sheet === 'update' ? 'settings' : st.sheet) + ':'; st.sheet = null; break;
          case 'help': st.help = !st.help; break;
          case 'skip': st.access = 'later'; break;
          case 'grant':
            st.access = true; st.sheet = null; st.kind = 'month'; st.at = TODAY;
            if (form === 'phone') st.toast = true;
            break;
          // The language belongs to the whole page, so every screen follows.
          case 'lang': st.lang = null; st.notice = false; focusKey = 'lang:' + arg; Mock.setLang(arg); return;
          case 'tour': st.sheet = null; st.tour = 0; st.net = null; st.kind = 'month'; st.at = TODAY; st.sel = null; st.allApps = false; break;
          case 'tournext':
            st.tour = st.tour === null ? 0 : st.tour + 1;
            if (st.tour >= TOUR.length) { st.tour = null; focusKey = 'kind:' + st.kind; }
            break;
          case 'tourback': st.tour = st.tour ? st.tour - 1 : null; if (st.tour === null) focusKey = 'kind:' + st.kind; break;
          case 'tourskip': st.tour = null; focusKey = 'kind:' + st.kind; break;
          default: return;
        }
        if (act !== 'grant') st.toast = false;
        if (act !== 'bar') hover = null;
        st.notice = false;
        render(false);
      }

      root.addEventListener('click', function (e) {
        const el = e.target.closest('[data-act]');
        if (!el || !root.contains(el) || el.disabled) return;
        if (!el.classList.contains('scrim')) focusKey = keyOf(el);
        run(el.getAttribute('data-act'), el.getAttribute('data-arg'));
      });

      root.addEventListener('focusin', function (e) {
        if (e.target === root) return; // the TV itself was clicked: the ring stays where it is drawn
        const el = e.target.closest('[data-f], [data-act]');
        if (el) focusKey = keyOf(el);
        Array.prototype.forEach.call(root.querySelectorAll('.is-focus'), function (x) { x.classList.remove('is-focus'); });
        const col = e.target.closest('[data-bar]');
        read(col ? Number(col.getAttribute('data-bar')) : null);
      });

      // The line above the chart reads out the bar under the pointer or the focus, so nothing hides in a tooltip.
      function read(i) {
        if (hover === i) return;
        hover = i;
        const out = root.querySelector('.readout');
        if (!out) return;
        enter();
        out.innerHTML = readout(figures(), i === null ? st.sel : i);
        Array.prototype.forEach.call(root.querySelectorAll('.col.is-read'), function (x) { x.classList.remove('is-read'); });
        const col = i === null ? null : root.querySelector('[data-bar="' + i + '"]');
        if (col) col.classList.add('is-read');
      }
      root.addEventListener('mouseover', function (e) {
        if (form === 'phone') return;
        const col = e.target.closest('[data-bar]');
        if (col) read(Number(col.getAttribute('data-bar')));
      });
      root.addEventListener('mouseleave', function () { if (form !== 'phone') read(null); });
      root.addEventListener('mouseout', function (e) {
        if (form === 'phone') return;
        if (e.target.closest('.c-cols') && !(e.relatedTarget && e.relatedTarget.closest && e.relatedTarget.closest('.c-cols'))) read(null);
      });

      root.addEventListener('keydown', function (e) {
        if (e.key === 'Enter' && e.target.matches('input.amount')) { e.preventDefault(); run('save'); return; }
        if (form !== 'tv') {
          // Typing in the limit box must not flip the page to another screen.
          if (e.target.matches('input') && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) e.stopPropagation();
          return;
        }
        // On a TV the arrow keys are the remote: the focus moves to the nearest control that way.
        // Backspace stands in for the remote's Back button.
        if (e.key === 'Backspace' && st.sheet) { e.preventDefault(); run('close', null); return; }
        if (e.key === 'Backspace' && st.tour !== null) { e.preventDefault(); run('tourback', null); return; }
        const dir = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];
        if (!dir) return;
        e.preventDefault();
        e.stopPropagation();
        const scope = root.querySelector('.pop, .tour-card') || root;
        const all = Array.prototype.filter.call(scope.querySelectorAll('button, [tabindex="0"]'), function (x) { return !x.disabled && x.offsetParent !== null && x !== root; });
        let from = document.activeElement;
        if (!from || from === root || !scope.contains(from)) from = root.querySelector('.is-focus') || firstFocus();
        if (!from) return;
        if (document.activeElement === root || !scope.contains(document.activeElement)) { from.focus({ preventScroll: true }); return; }
        const a = from.getBoundingClientRect();
        // Up and down stay in the column they started in while it has somewhere to go,
        // so Down from a bar reaches the apps under the chart and not the limit beside it.
        const zone = dir[1] ? from.closest('.tv-side, .tv-main') : null;
        let best = null, bestScore = Infinity, bestHome = false;
        all.forEach(function (x) {
          if (x === from) return;
          const home = !!zone && zone.contains(x);
          if (bestHome && !home) return;
          const b = x.getBoundingClientRect();
          const along = dir[0] ? (dir[0] > 0 ? b.left - a.right : a.left - b.right) : (dir[1] > 0 ? b.top - a.bottom : a.top - b.bottom);
          if (along < -2) return;
          const across = dir[0]
            ? Math.max(0, Math.max(a.top, b.top) - Math.min(a.bottom, b.bottom))
            : Math.max(0, Math.max(a.left, b.left) - Math.min(a.right, b.right));
          // In a card, left and right keep to their row or the one beside it: Right from Close must not jump up to a language.
          if (dir[0] && across > 80 && scope !== root) return;
          const score = Math.max(0, along) + across * 4;
          if (score < bestScore || (home && !bestHome)) { bestScore = score; best = x; bestHome = home; }
        });
        if (best) { best.focus({ preventScroll: true }); if (best.scrollIntoView) best.scrollIntoView({ block: 'nearest' }); }
      });

      // Cards are placed by measuring, and the measures change once the typeface has arrived.
      if (document.fonts && document.fonts.ready) {
        document.fonts.ready.then(function () { if (st && root.isConnected) { place(); placeTour(); } });
      }

      return {
        show: function (id) {
          st = fresh(presets[id]);
          extra = 0;
          focusKey = st.focus || null;
          hover = null;
          render(true);
        },
        // The colours or the language of the page changed.
        refresh: function () { if (st) render(false); },
        act: function (name) {
          const at = name.indexOf(':');
          if (at < 0) run(name, null); else run(name.slice(0, at), name.slice(at + 1));
        },
        escape: function () {
          if (!st) return false;
          if (st.sheet) { run('close', null); return true; }
          if (st.tour !== null) { run('tourskip', null); return true; }
          return false;
        },
        destroy: function () {
          clearInterval(timer);
          cancelAnimationFrame(raf);
          root.remove();
        }
      };
    };
  }

  window.NetOdo = {
    create: create,
    TODAY: TODAY,
    icon: icon,
    // The Findings page is written in English, whatever the screens speak.
    odoHtml: function (value) { useLang('en'); return odoHtml(value); },
    odoPaint: odoPaint
  };
})();
