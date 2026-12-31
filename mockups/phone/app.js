/* NetOdometer mockups: the Phone tab. Throwaway, not app code.
   The app itself is drawn by ../app/app.js. This file only says which screens the tab shows:
   the state each one starts in, the note under it and the buttons offered beside the note. */
(function () {
  'use strict';

  const Mock = window.Mock;
  const WAITING = 'Waiting for your review';

  const SCREENS = {
    'p-access': { access: 'ask' },
    'p-tour': { tour: 0 },
    'p-tour-period': { tour: 2 },
    'p-overview': {},
    'p-bar': { sel: 10 },
    'p-apps': { scroll: 560 },
    'p-network': { net: 'mobile' },
    'p-limit': { net: 'mobile', sheet: 'limit' },
    'p-alert': { net: 'mobile', notice: true },
    'p-past': { at: new Date(2026, 10, 10) },
    'p-day': { kind: 'day', at: new Date(2026, 11, 11) },
    'p-later': { access: 'later' },
    'p-update': { update: 'offer' },
    'p-settings': { sheet: 'settings' },
    'p-french': { lang: 'fr', net: 'mobile' }
  };

  Mock.group({
    id: 'phone',
    name: 'Phone',
    about: 'Android phones, and tablets held upright. The same dashboard, rearranged for one hand: what is pressed most often is at the bottom.',
    status: WAITING,
    waiting: true,
    size: [390, 844],
    card: 250,
    create: window.NetOdo.create('phone', SCREENS),
    screens: [
      {
        id: 'p-access', name: 'The first open',
        note: 'Today this is a paragraph in a box above the chart. Here it is the first screen, with the one thing to do said in three steps and a picture of the switch to look for. Not now still lets the app count from today. The language can be changed at the top right: the app starts in the phone\'s language, and this is for when that is the wrong one, before anything has to be read.',
        tries: [['Open settings', 'grant'], ['Not now', 'skip'], ['The switch is greyed out?', 'help'], ['Fran\u00e7ais', 'lang:fr'], ['English', 'lang:en']]
      },
      {
        id: 'p-tour', name: 'The walkthrough',
        note: 'Shown once, right after the first open. Four stops, each on a real part of the screen, with everything else dimmed. Each card says one thing in two lines. Skip leaves at any stop, and Settings brings the walkthrough back.',
        tries: [['Next stop', 'tournext'], ['Skip', 'tourskip']]
      },
      {
        id: 'p-tour-period', name: 'The walkthrough, third stop',
        note: 'The card goes where the part it explains leaves room: above the bar at the bottom here, below the drums on the first stop. The page slides by itself when a part is further down.',
        tries: [['Next stop', 'tournext'], ['Skip', 'tourskip']]
      },
      {
        id: 'p-overview', name: 'This month',
        note: 'Networks are three buttons across the top, each with its own total, and the chosen one is an ivory plate. The arrows and Day, Week, Month, Year move from the top of the screen to a bar at the bottom, within reach of a thumb, and they stay there while the page scrolls.',
        tries: [['A month earlier', 'earlier'], ['Week', 'kind:week'], ['Pick Wi-Fi', 'net:wifi']]
      },
      {
        id: 'p-bar', name: 'Tapping a bar',
        note: 'The app already reads a bar out on the first tap and opens the day on the second, but nothing says the second tap exists. Here the card that reads the bar out carries a button for it. A second tap still works.',
        tries: [['See its hours', 'open:10']]
      },
      {
        id: 'p-apps', name: 'Further down',
        note: 'The panel scrolls away with the page, as in the app today, which leaves the whole screen to the chart and the apps. The bar at the bottom stays.',
        tries: [['Show all apps', 'apps']]
      },
      {
        id: 'p-network', name: 'A network with a limit',
        note: 'The limit scale sits under the drums at full width, and the button to change it is a real button in place of underlined text. The dashed line on the chart is the daily amount that keeps within the limit.',
        tries: [['Change the limit', 'limit'], ['All networks', 'net:']]
      },
      {
        id: 'p-limit', name: 'Setting a limit',
        note: 'A sheet from the bottom, with the amount large and the minus and plus buttons big enough for a thumb. Back or a tap outside closes it.',
        tries: [['5 GB more', 'more'], ['Save limit', 'save']]
      },
      {
        id: 'p-alert', name: 'A warning arrives',
        note: 'The notification Android shows at 80% of a limit, with the app\'s own wording. Opening it lands here, on that network, where the scale already shows the same state in the same colour.'
      },
      {
        id: 'p-past', name: 'An earlier month',
        note: 'Away from the present, one button floats above the bottom bar to come straight back. Today the only way back is to press the right arrow once per month.',
        tries: [['Back to this month', 'now'], ['Earlier still', 'earlier']]
      },
      {
        id: 'p-day', name: 'One day, by the hour',
        note: 'Every third hour is labelled so the labels never touch.',
        tries: [['The day before', 'earlier'], ['Back to today', 'now']]
      },
      {
        id: 'p-later', name: 'Without usage access',
        note: 'If the first screen was skipped: the app counts from today, and a short box above the chart says what is missing and offers the way to get it. It leaves once access is given.',
        tries: [['Allow usage access', 'grant']]
      },
      {
        id: 'p-update', name: 'A new version',
        note: 'New in the app since the first round. The offer sits above the chart, in the same place and shape as the usage access box, so a phone has one spot for things that need a decision. Pressing Update turns the button into a line that fills. Android then asks to confirm, and the first time also to let NetOdometer install apps.',
        tries: [['Update', 'update'], ['The download fails', 'updatefail']]
      },
      {
        id: 'p-settings', name: 'Settings',
        note: 'A sheet with the state of usage access, the switch for the daily look for a new version, the language, the way back into the walkthrough, and what the figures mean as a short list. The version number is the last line.',
        tries: [['Fran\u00e7ais', 'lang:fr'], ['English', 'lang:en'], ['Show the walkthrough', 'tour']]
      },
      {
        id: 'p-french', name: 'In French',
        note: 'French runs about a quarter longer than English. The network buttons grow with their names, and the period buttons share the width equally, so nothing is cut off.',
        tries: [['Modifier la limite', 'limit'], ['Tous', 'net:']]
      }
    ]
  });
})();
