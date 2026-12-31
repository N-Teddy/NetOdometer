/* NetOdometer mockups: the TV tab. Throwaway, not app code.
   The app itself is drawn by ../app/app.js. This file only says which screens the tab shows:
   the state each one starts in, the note under it and the buttons offered beside the note.

   In the preview, click the TV once and the arrow keys become the remote: they move the
   focus ring, Enter is OK, and Backspace or Esc is Back. */
(function () {
  'use strict';

  const Mock = window.Mock;
  const WAITING = 'Waiting for your review';

  // focus says where the ring starts, as "action:value" of the control.
  const SCREENS = {
    't-overview': {},
    't-chart': { focus: 'bar:11' },
    't-network': { net: 'wifi', focus: 'net:wifi' },
    't-limit': { net: 'wifi', sheet: 'limit' },
    't-apps': { sheet: 'apps' },
    't-wired': { net: 'wired', focus: 'net:wired' },
    't-access': { access: 'ask' },
    't-tour': { tour: 0 },
    't-settings': { sheet: 'settings' },
    't-update': { update: 'offer', sheet: 'update' },
    't-french': { lang: 'fr', net: 'wifi', focus: 'net:wifi' }
  };

  Mock.group({
    id: 'tv',
    name: 'TV',
    about: 'Android TV, Google TV and Fire TV. Today the TV shows the computer\'s page with slightly larger type, and reaching the apps means walking the focus down a long page. Here everything is on one screen. Click the TV, then use the arrow keys as the remote.',
    status: WAITING,
    waiting: true,
    size: [1280, 720],
    create: window.NetOdo.create('tv', SCREENS),
    screens: [
      {
        id: 't-overview', name: 'This month',
        note: 'One screen, nothing to scroll. The outer 5% of the picture is left empty, as Android asks, because TVs cut off their edges. The three busiest apps are plain text in a row, not boxes, which gives the chart and the list room. The ring starts on the period, so the first press of the remote does something you can see.',
        tries: [['A month earlier', 'earlier'], ['Week', 'kind:week'], ['Pick Wi-Fi', 'net:wifi']]
      },
      {
        id: 't-chart', name: 'Walking along the chart',
        note: 'Left and right walk from bar to bar, as they do today. What changes is where the figures appear: on the line above the chart, in type large enough for the sofa, in place of a small box drawn over the bars. OK opens the day.',
        tries: [['Open this day', 'bar:11']]
      },
      {
        id: 't-network', name: 'A network with a limit',
        note: 'The limit sits under the list of networks, where there was spare height. The panel and the chart keep their size whichever network is chosen, so nothing is squeezed. The chosen network is a solid plate; the ring is only ever the focus.',
        tries: [['Change the limit', 'limit'], ['All networks', 'net:']]
      },
      {
        id: 't-limit', name: 'Setting a limit',
        note: 'There is no keyboard on a remote, so the amount only moves with minus and plus, 5 GB a press. The ring starts on plus. Back closes the card and returns the ring to the button that opened it.',
        tries: [['5 GB more', 'more'], ['5 GB less', 'less'], ['Save limit', 'save']]
      },
      {
        id: 't-apps', name: 'Every app',
        note: 'The three busiest apps are always on the main screen. The rest are one press away, in a card that fits them all without scrolling.',
        tries: [['Close', 'close']]
      },
      {
        id: 't-wired', name: 'A wired connection',
        note: 'Android keeps no record of apps on a wired connection. The app says so in the place where the apps would be, in the words it uses today.',
        tries: [['All networks', 'net:']]
      },
      {
        id: 't-access', name: 'The first open',
        note: 'The same request as on a phone, laid out for a wide screen. The adb command for TVs that have no usage access screen stays, set apart so it does not get in the way of everyone else. The language is at the top right, one press of Up from the buttons, each written in its own words.',
        tries: [['Open settings', 'grant'], ['Not now', 'skip'], ['Fran\u00e7ais', 'lang:fr'], ['English', 'lang:en']]
      },
      {
        id: 't-tour', name: 'The walkthrough',
        note: 'Shown once, the first time the dashboard opens. The ring starts on Next, so OK moves on and Back goes one stop back. Four stops, then it is gone until Settings asks for it again.',
        tries: [['Next stop', 'tournext'], ['Skip', 'tourskip']]
      },
      {
        id: 't-settings', name: 'Settings',
        note: 'Reached from the button at the top right. What can be changed is on the left: the daily look for a new version, the language and the walkthrough. What the figures mean is on the right.',
        tries: [['Fran\u00e7ais', 'lang:fr'], ['English', 'lang:en'], ['Close', 'close']]
      },
      {
        id: 't-update', name: 'A new version',
        note: 'New in the app since the first round. Today the offer is a card above the chart, and on a TV that means a longer page to walk down. Here it is a card over the screen with the ring already on Update, so one press of OK takes it and Back leaves it. After Not now it waits in Settings, and a dot marks the Settings button until then.',
        tries: [['Update', 'update'], ['Not now', 'close'], ['The download fails', 'updatefail']]
      },
      {
        id: 't-french', name: 'In French',
        note: 'The same screen in French, with a network chosen so the limit shows. The top row has room for the longer period names.',
        tries: [['Tous les r\u00e9seaux', 'net:'], ['Semaine', 'kind:week']]
      }
    ]
  });
})();
