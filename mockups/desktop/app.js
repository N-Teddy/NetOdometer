/* NetOdometer mockups: the Computer tab. Throwaway, not app code.
   The app itself is drawn by ../app/app.js. This file only says which screens the tab shows:
   the state each one starts in, the note under it and the buttons offered beside the note. */
(function () {
  'use strict';

  const Mock = window.Mock;
  const WAITING = 'Waiting for your review';

  // What each screen starts as. Anything left out keeps its usual value: this month, all networks.
  const SCREENS = {
    'd-overview': {},
    'd-network': { net: 'home' },
    'd-limit': { net: 'home', sheet: 'limit' },
    'd-over': { net: 'hotspot' },
    'd-day': { kind: 'day', at: new Date(2026, 11, 12) },
    'd-year': { kind: 'year' },
    'd-apps': { allApps: true, scroll: 400 },
    'd-settings': { sheet: 'settings' },
    'd-update': { update: 'offer' },
    'd-reading': { reading: true },
    'd-tour': { tour: 0 },
    'd-french': { lang: 'fr', net: 'home' }
  };

  Mock.group({
    id: 'computer',
    name: 'Computer',
    about: 'Windows, Linux and macOS, at the size the window opens at. Open any screen to use it like the real app: the drums turn, the arrows step through time and every network can be picked.',
    status: WAITING,
    waiting: true,
    size: [1080, 860],
    create: window.NetOdo.create('desk', SCREENS),
    screens: [
      {
        id: 'd-overview', name: 'This month',
        note: 'Networks move to a column of their own, so there is one place to choose from instead of a list at the top and another at the bottom. The chosen network is an ivory plate, the same ivory as the live drum. The date now sits between its two arrows. Only the last drum is ivory, as on the app icon: it is the one that turns while data flows. Point at a bar and the line above the chart reads it out. Select it to open that day.',
        tries: [['A month earlier', 'earlier'], ['Week', 'kind:week'], ['Pick Office', 'net:office']]
      },
      {
        id: 'd-network', name: 'A network with a limit',
        note: 'The limit is a scale with a bell where each warning comes, at 80% and at 100%. The dashed line across the chart is the daily amount that keeps within the limit, so the days that ran over stand out. The chart gives up some of its height to the scale, so the window still fits without scrolling.',
        tries: [['Change the limit', 'limit'], ['All networks', 'net:']]
      },
      {
        id: 'd-limit', name: 'Setting a limit',
        note: 'The card opens beside the button that asked for it. Minus and plus move in steps of 5 GB, or type any amount. Esc or a click outside closes it.',
        tries: [['5 GB more', 'more'], ['Save limit', 'save']]
      },
      {
        id: 'd-over', name: 'Over a limit',
        note: 'The scale turns red and says by how much. The same red marks the network in the column on the left, so it is seen from any view.',
        tries: [['Remove its limit', 'remove']]
      },
      {
        id: 'd-day', name: 'One day, by the hour',
        note: 'Reached by selecting a bar in the month. The date between the arrows says which day this is, and one button returns to today. Hours open nothing further, so they only read out.',
        tries: [['Back to today', 'now'], ['Month', 'kind:month']]
      },
      {
        id: 'd-year', name: 'A year',
        note: 'Months that have not come yet are short grey stubs, not empty space. The line under the chart says when the records begin, as the app does today.',
        tries: [['Last year', 'earlier']]
      },
      {
        id: 'd-apps', name: 'Every program',
        note: 'The first six fit the window, with room around them. Asking for all of them lengthens the page, which scrolls under the panel while the drums stay in view. Each thin bar shows download and upload in the same two colours as the chart.',
        tries: [['Show fewer', 'apps']]
      },
      {
        id: 'd-settings', name: 'Settings',
        note: 'Opened from the foot of the networks column. New here: the language, which starts as the system\'s, and the way back into the walkthrough. The switch for the daily look for a new version says in one line what it sends, and the version number closes the card. What the figures mean is a short list in place of one paragraph.',
        tries: [['Fran\u00e7ais', 'lang:fr'], ['English', 'lang:en'], ['Show the walkthrough', 'tour']]
      },
      {
        id: 'd-update', name: 'A new version',
        note: 'New in the app since the first round: about once a day it asks GitHub whether a newer version is out. Today the offer is a card above the chart, which pushes the chart down. Here it waits at the foot of the networks column, where there is room, and the figures stay where they are. Nothing is downloaded until Update is pressed. On a Mac the button reads Open download page.',
        tries: [['Update', 'update'], ['The download fails', 'updatefail'], ['Open settings', 'settings']]
      },
      {
        id: 'd-reading', name: 'The first seconds',
        note: 'While the app reads the system\'s records for the first time. The drums wait at zero and the page says what is happening.'
      },
      {
        id: 'd-tour', name: 'The walkthrough',
        note: 'Shown once, the first time the dashboard opens. Four stops, each on a real part of the screen: the total, the networks, the period and the chart. Everything else dims. Skip leaves at any stop, Esc does the same, and Settings brings it back.',
        tries: [['Next stop', 'tournext'], ['Skip', 'tourskip']]
      },
      {
        id: 'd-french', name: 'In French',
        note: 'Every word, and what follows from the language: a decimal comma, Go for GB, the date in French order. The longest labels still fit their buttons. The switch in the bar at the top of this page turns every screen to English, French or Spanish.',
        tries: [['Pick Bureau', 'net:office'], ['Open settings', 'settings']]
      }
    ]
  });
})();
