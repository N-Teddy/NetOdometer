/* NetOdometer mockups: the Findings tab. Throwaway, not app code.
   One long page: what the app looks like today, what gets in the way, and what the three
   other tabs change about it. The numbered pins on the picture match the numbered list. */
(function () {
  'use strict';

  const Mock = window.Mock;
  const NetOdo = window.NetOdo;

  // Where each pin sits on the picture, in percent from its top left corner.
  const PINS = [
    [1, 47, 4.2], [2, 11.6, 4.2], [2, 20, 80.5], [3, 31.6, 15], [4, 72, 13],
    [5, 24, 23.3], [6, 14, 85.5], [7, 86, 83], [8, 41, 55]
  ];

  const PROBLEMS = [
    ['Which month is this?', 'The two arrows stand alone. The date they change is only in the small line under the number, and the only way back to today is to press the right arrow once per month.', 'd-day', 'The date sits between its arrows'],
    ['Two controls for one choice', 'The list at the top left and the Networks list at the bottom both pick a network, and the rows at the bottom don\u2019t look like something to press.', 'd-overview', 'One column of networks'],
    ['The loudest digits matter least', 'Three ivory drums pull the eye to the megabytes before the gigabytes. The app\u2019s own icon has one ivory drum, not three.', 'd-overview', 'One ivory drum, as on the icon'],
    ['A graph with no scale', 'The speed trace has no figure on it, so a peak can\u2019t be read as an amount, and nothing says how much time it covers.', 'd-overview', 'A scale and a time axis'],
    ['The limit hides', 'Change limit is small underlined text. Whether a network is near its limit shows only after choosing that network and the Month view.', 'd-network', 'A scale, and every limit in the list'],
    ['One colour, two meanings', 'Teal means download in the chart, but in both lists the same teal bar means share of the busiest. Orange never appears in the lists.', 'd-apps', 'Teal and orange mean one thing each'],
    ['Figures behind a hover', 'How much of a network or a program was download and how much upload is in a tooltip, which needs a mouse. A finger or a remote never sees it.', 'd-apps', 'Every bar shows both'],
    ['A door with no sign', 'Selecting a bar opens that day, and on a phone a second tap does. Nothing on the screen says so.', 'p-bar', 'The chart says it, and offers a button']
  ];

  const PLATFORMS = [
    ['Phone', 'phone', [
      'The period buttons and arrows wrap onto two rows at the very top of the screen, the part a thumb reaches least.',
      'The request for usage access, the one thing a new user must do, is a long paragraph in a box above the chart.',
      'The limit is set in a small card hanging from the underlined link.'
    ], 'The period moves to a bar at the bottom. Usage access gets a first screen of its own. The limit opens as a sheet with thumb-sized buttons.'],
    ['TV', 'tv', [
      'It is the computer\u2019s page with type two points larger: small from a sofa.',
      'The page is taller than the screen. A remote can only scroll by moving the focus, so reaching the last app means walking down every row above it.',
      'The labels on the chart, and the box that reads out a bar, are set smaller than everything else on the screen.'
    ], 'Everything fits one screen, with a clear margin all round. Type is sized for three metres. The focus ring is thick, and it never has to scroll.'],
    ['Computer', 'computer', [
      'The panel, the chart and the two lists are stacked, so the lists start below the fold in a short window.',
      'Settings is a lone icon in the far corner, a long way from everything else.',
      'Days still to come look the same as days with no usage.'
    ], 'Networks take a column on the left, which leaves the chart and the programs room to fit the opening window with nothing to scroll.']
  ];

  const COLOURS = [
    ['Panel', '#12343B', 'The instrument panel, in both themes'], ['Ivory', '#F3EFE2', 'Type on the panel, and the live drum'],
    ['Download', '#2DA9B5', 'Download, everywhere and only that'], ['Upload', '#E98A33', 'Upload, everywhere and only that'],
    ['Close', '#F2C037', 'A limit past 80%'], ['Over', '#FF7A6B', 'A limit past 100%'],
    ['Page, dark', '#0B1A1E', 'Under the panel in the dark theme'], ['Page, light', '#F6F4EC', 'A warmer white than today, nearer the ivory']
  ];

  // What changed after the first review, each with the screen that shows it.
  const ROUND2 = [
    ['Three languages', 'English, French and Spanish, switched in the bar at the top of this page or in the app\u2019s own Settings. With the words go the decimal comma, Go for GB and the order of a date. French runs about a quarter longer than English, and every label still fits.', 'd-french', 'The computer in French'],
    ['Room on the TV', 'The outer 5% of the picture is now empty, as Android asks. The limit moved under the list of networks, where there was spare height, so the panel and the chart stopped changing size. The three busiest apps are plain text, not boxes, and Settings went to the top right.', 't-network', 'A network with a limit, on TV'],
    ['A walkthrough', 'Four stops on the first open: the total, the networks, the period, the chart. Each rings a real part of the screen and says one thing. It can be skipped at any stop and opened again from Settings.', 'p-tour', 'The walkthrough on a phone'],
    ['The chosen network', 'The bar down the left edge is gone. The chosen network is a solid ivory plate, the same ivory as the one live drum, and the period buttons lost their outline to match.', 'd-overview', 'The computer, this month'],
    ['More air', 'Spacing now follows one scale: 8, 12, 16, 24, 32. Groups sit further apart than the things inside them, lists show six rows in place of eight, and on a computer each speed sits under its own name.', 'd-network', 'A network with a limit'],
    ['Updates, new in the app', 'The app now looks for a newer version about once a day and offers it with one button. The mockups give the offer a quiet place on each screen: the foot of the networks column on a computer, above the chart on a phone, and on a TV a card over the screen with the ring on Update. Settings gains the switch that turns the look off, and the version number.', 'd-update', 'A new version, on a computer']
  ];

  function pins() {
    return PINS.map(function (p) { return '<i style="left:' + p[1] + '%;top:' + p[2] + '%">' + p[0] + '</i>'; }).join('');
  }

  function drums(old) {
    return '<figure class="fd-drums' + (old ? ' is-old' : '') + '"><div class="no-app" data-theme="dark"><div class="cluster">' + NetOdo.odoHtml(109.412) + '</div></div>' +
      '<figcaption>' + (old ? 'Today: three ivory drums' : 'Proposed: one, the drum that turns as data flows') + '</figcaption></figure>';
  }

  function html() {
    return '<div class="fd">' +
      '<header class="fd-top"><h2>The dashboard is already clear and honest. It reads the same on every screen, and that is the problem.</h2>' +
      '<p>One layout serves a 27 inch monitor, a phone held in one hand and a TV across the room. I read that layout in the code and in the two pictures in the docs folder, then drew a version for each of the three. Nothing here changes what the app measures: the same figures, in places that suit each screen.</p></header>' +

      '<section class="fd-sec"><h3>Changed after your first review</h3><ul class="fd-round">' + ROUND2.map(function (r) {
        return '<li><b>' + r[0] + '</b><p>' + r[1] + '</p><a href="#' + r[2] + '">' + r[3] + '</a></li>';
      }).join('') + '</ul></section>' +

      '<section class="fd-sec"><h3>Worth keeping</h3><ul class="fd-keep">' +
        '<li><b>The drums.</b> Nothing else that counts data has them, and they move. They stay the largest thing on every screen.</li>' +
        '<li><b>The dark panel in both themes,</b> and its teal and ivory. They are the app\u2019s face, and its icon.</li>' +
        '<li><b>Barlow,</b> already shipped with the app. The proposal uses the same three weights and adds no typeface.</li>' +
        '<li><b>The plain wording.</b> Nearly every line of text in the mockups is the app\u2019s own.</li></ul></section>' +

      '<section class="fd-sec"><h3>What gets in the way</h3>' +
        '<div class="fd-audit"><figure class="fd-shot"><div class="fd-img"><img src="findings/current-light.png" alt="The dashboard today, light theme, with the Home network chosen" width="1598" height="1131">' + pins() + '</div>' +
        '<figcaption>The app today, from docs/dashboard-light.png</figcaption></figure>' +
        '<ol class="fd-list">' + PROBLEMS.map(function (p) {
          return '<li><b>' + p[0] + '</b><p>' + p[1] + '</p><a href="#' + p[2] + '">' + p[3] + '</a></li>';
        }).join('') + '</ol></div></section>' +

      '<section class="fd-sec"><h3>The first thing you will notice</h3><div class="fd-pair">' + drums(true) + drums(false) + '</div></section>' +

      '<section class="fd-sec"><h3>Screen by screen</h3><div class="fd-cols">' + PLATFORMS.map(function (p) {
        return '<article><h4>' + p[0] + '</h4><p class="fd-label">Today</p><ul>' + p[2].map(function (t) { return '<li>' + t + '</li>'; }).join('') + '</ul>' +
          '<p class="fd-label">Proposed</p><p>' + p[3] + '</p><a href="#' + p[1] + '">Open the ' + p[0] + ' tab</a></article>';
      }).join('') + '</div></section>' +

      '<section class="fd-sec"><h3>Colour and type</h3><div class="fd-tokens"><ul class="fd-swatches">' + COLOURS.map(function (c) {
        return '<li><i style="background:' + c[1] + '"></i><b>' + c[0] + '</b><code>' + c[1] + '</code><span>' + c[2] + '</span></li>';
      }).join('') + '</ul>' +
        '<div class="fd-type"><p class="fd-t1">109.412 GB</p><p class="fd-t2">By day</p><p class="fd-t3">used this month on all networks</p><p class="fd-t4">Records start on 21 October 2026.</p>' +
        '<p class="fd-note">Barlow SemiBold for figures, Medium for headings and names, Regular for the rest. Four sizes on a computer and a phone, each about a third larger on a TV.</p></div></div></section>' +

      '<section class="fd-sec"><h3>What it would ask of the code</h3><ul class="fd-keep fd-wide">' +
        '<li><b>Already in the app:</b> every figure shown, the kind of each network for its icon, which network is connected, the limit and its three states, and the two-tap and arrow-key handling of the chart.</li>' +
        '<li><b>New, and small:</b> the state of every limit in the network list, an average line or a daily allowance line on the chart, and a scale on the speed trace. Each is arithmetic on figures the app already holds.</li>' +
        '<li><b>Mostly layout:</b> three arrangements of the same pieces in place of one that bends. The app already tells narrow screens and TVs apart, so the switch points exist.</li>' +
        '<li><b>Languages are the largest piece:</b> today every word is written straight into the screens and the code. Each one moves to a resource file, one per language, and sizes and dates go through the language\u2019s own format. About 160 pieces of text per language.</li>' +
        '<li><b>The walkthrough:</b> one overlay that knows where four parts of the screen are, and one saved setting to remember it was seen.</li></ul></section>' +
      '</div>';
  }

  Mock.group({
    id: 'findings',
    name: 'Findings',
    about: 'What the app looks like today, what gets in the way, and what the other three tabs change. Start here.',
    status: 'Waiting for your review',
    waiting: true,
    mount: function (host) {
      host.innerHTML = html();
      Array.prototype.forEach.call(host.querySelectorAll('.odo'), function (el) { NetOdo.odoPaint(el, 109.412); });
      return { refresh: function () {}, destroy: function () { host.innerHTML = ''; } };
    }
  });
})();
