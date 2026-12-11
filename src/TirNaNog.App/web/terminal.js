// Das Terminal einer Sitzung. Die Seite kennt nur ihr Fenster: Ausgabe kommt als Nachricht herein, Eingabe
// und Größe gehen als Nachricht hinaus. Mit dem Dienst spricht die Oberfläche, nicht diese Seite.
(function () {
  'use strict';

  const host = window.chrome.webview;
  const post = message => host.postMessage(message);

  const terminal = new Terminal({
    fontFamily: '"Cascadia Mono", "Cascadia Code", Consolas, monospace',
    fontSize: 13,
    lineHeight: 1.15,
    cursorBlink: true,
    scrollback: 10000,
    theme: {
      // Dieselben Töne wie Theme.xaml: Grund TerminalColor, Blau der Akzent, Gelb, Grün und Rot die Zustände.
      background: '#0f1114',
      foreground: '#e6eaf0',
      cursor: '#e6eaf0',
      cursorAccent: '#0f1114',
      selectionBackground: '#2f4a6b',
      black: '#1e2126', red: '#ff8a80', green: '#5fd68f', yellow: '#ffb84d',
      blue: '#78b8ff', magenta: '#c792ea', cyan: '#56d4dd', white: '#e6eaf0',
      brightBlack: '#8f99a6', brightRed: '#ff9f97', brightGreen: '#74e0a0', brightYellow: '#ffc766',
      brightBlue: '#8cc4ff', brightMagenta: '#d9b3f5', brightCyan: '#7fe3ea', brightWhite: '#ffffff',
    },
  });
  const fit = new FitAddon.FitAddon();
  terminal.loadAddon(fit);
  terminal.open(document.getElementById('terminal'));

  // Strg+C kopiert, wenn etwas markiert ist, sonst unterbricht es wie gewohnt. Strg+V und Strg+Umschalt+V
  // fügen ein: xterm.js soll die Taste nicht selbst senden, dann greift das Einfügen des Browsers.
  terminal.attachCustomKeyEventHandler(event => {
    if (event.type !== 'keydown' || !event.ctrlKey || event.altKey) {
      return true;
    }

    const key = event.key.toLowerCase();
    if (key === 'c' && (event.shiftKey || terminal.hasSelection())) {
      navigator.clipboard.writeText(terminal.getSelection()).catch(() => { });
      terminal.clearSelection();
      return false;
    }

    return key !== 'v';
  });

  terminal.onData(data => post({ t: 'input', d: data }));
  terminal.onBinary(data => post({ t: 'binary', d: data }));
  terminal.onResize(size => post({ t: 'resize', cols: size.cols, rows: size.rows }));

  function bytes(base64) {
    const text = atob(base64);
    const result = new Uint8Array(text.length);
    for (let i = 0; i < text.length; i++) {
      result[i] = text.charCodeAt(i);
    }

    return result;
  }

  host.addEventListener('message', event => {
    const message = event.data;
    if (typeof message === 'string') {
      // Ausgabe der Sitzung als Bytes; xterm.js setzt UTF-8 auch über Stückgrenzen richtig zusammen.
      terminal.write(bytes(message));
      return;
    }

    switch (message.t) {
      case 'reset':
        terminal.reset();
        break;
      case 'notice':
        terminal.reset();
        terminal.write('\x1b[2m' + message.d + '\x1b[0m');
        break;
      case 'focus':
        terminal.focus();
        break;
    }
  });

  window.addEventListener('focus', () => post({ t: 'focused' }));

  function refit() {
    try {
      fit.fit();
    } catch {
      // Noch ohne Größe (Fenster minimiert); die nächste Änderung holt es nach.
    }
  }

  new ResizeObserver(refit).observe(document.getElementById('terminal'));
  refit();
  post({ t: 'ready', cols: terminal.cols, rows: terminal.rows });
})();
