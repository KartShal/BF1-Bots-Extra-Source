// Русский перевод пульта ИИ-патча: накладывается на страницу, логику и значения не трогает.
// Перед этим файлом сборка (build.py) объявляет const RU_DICT = {...};
(function () {
  "use strict";

  const han = /[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef「」]/;
  const alnum = /[A-Za-z0-9\u0400-\u04ff]/;
  const SKIP = { SCRIPT: true, STYLE: true, TEXTAREA: true };
  const ATTRS = ["title", "placeholder", "aria-label", "data-search"];
  const PUNCT = [
    [/[，、]/g, ", "],
    [/。/g, ". "],
    [/：/g, ": "],
    [/；/g, "; "],
    [/（/g, " ("],
    [/）/g, ")"],
    [/「/g, "«"],
    [/」/g, "»"],
    [/？/g, "?"],
    [/！/g, "!"],
    [/～/g, "–"],
    [/\u3000/g, " "],
    [/ {2,}/g, " "],
    [/ +([.,:;)])/g, "$1"],
  ];

  window.__ruMissing = new Set();

  // Ключи словаря по первому символу; внутри каждой группы самые длинные первыми.
  const byFirst = new Map();
  Object.keys(RU_DICT)
    .filter(function (k) { return k.length > 0; })
    .sort(function (a, b) { return b.length - a.length; })
    .forEach(function (k) {
      const c = k.charAt(0);
      if (!byFirst.has(c)) byFirst.set(c, []);
      byFirst.get(c).push(k);
    });

  function clean(s) {
    for (const pair of PUNCT) s = s.replace(pair[0], pair[1]);
    return s;
  }

  function greedy(core) {
    let acc = "";
    let i = 0;
    while (i < core.length) {
      const cands = byFirst.get(core.charAt(i));
      let hit = null;
      if (cands) {
        for (const k of cands) {
          if (core.startsWith(k, i)) { hit = k; break; }
        }
      }
      if (hit === null) {
        acc += core.charAt(i);
        i += 1;
        continue;
      }
      const r = RU_DICT[hit];
      if (alnum.test(acc.slice(-1)) && alnum.test(r.charAt(0))) acc += " ";
      acc += r;
      if (alnum.test(r.slice(-1)) && alnum.test(core.charAt(i + hit.length))) acc += " ";
      i += hit.length;
    }
    return acc;
  }

  function translate(s) {
    if (!han.test(s)) return s;
    const core = s.trim();
    const lead = s.slice(0, s.length - s.trimStart().length);
    const trail = s.slice(s.trimEnd().length);
    const body = Object.prototype.hasOwnProperty.call(RU_DICT, core)
      ? RU_DICT[core]
      : greedy(core);
    const res = lead + clean(body) + trail;
    if (han.test(res)) window.__ruMissing.add(s);
    return res;
  }

  function fixText(node) {
    const p = node.parentNode;
    if (p && p.nodeType === 1 && SKIP[p.tagName]) return;
    const old = node.nodeValue;
    if (typeof old !== "string") return;
    const nv = translate(old);
    if (nv !== old) node.nodeValue = nv;
  }

  function fixAttr(el, name) {
    if (!el.hasAttribute(name)) return;
    const old = el.getAttribute(name);
    const nv = translate(old);
    if (nv !== old) el.setAttribute(name, nv);
  }

  function fixElement(el) {
    // У <option> значение берётся из текста; сохраняем исходный текст до перевода.
    if (el.tagName === "OPTION" && !el.hasAttribute("value")) {
      el.setAttribute("value", el.textContent);
    }
    for (const name of ATTRS) fixAttr(el, name);
  }

  function walk(node) {
    if (node.nodeType === 1) {
      fixElement(node);
      if (SKIP[node.tagName]) return;
      for (const child of Array.from(node.childNodes)) walk(child);
    } else if (node.nodeType === 3) {
      fixText(node);
    }
  }

  function start() {
    walk(document.documentElement);
    const mo = new MutationObserver(function (records) {
      for (const r of records) {
        if (r.type === "childList") {
          for (const n of Array.from(r.addedNodes)) walk(n);
        } else if (r.type === "characterData") {
          fixText(r.target);
        } else if (r.type === "attributes") {
          if (r.target.nodeType === 1) fixAttr(r.target, r.attributeName);
        }
      }
    });
    mo.observe(document.documentElement, {
      subtree: true,
      childList: true,
      characterData: true,
      attributes: true,
      attributeFilter: ATTRS,
    });
  }

  const origConfirm = window.confirm;
  window.confirm = function (msg) {
    return origConfirm.call(window, translate(String(msg)));
  };
  const origAlert = window.alert;
  window.alert = function (msg) {
    return origAlert.call(window, translate(String(msg)));
  };

  // Russian labels are longer than Chinese ones: keep the side menu aligned and let buttons grow.
  const style = document.createElement("style");
  style.textContent = "nav button{text-align:left} button{height:auto;white-space:normal} .primary,.tuning-shortcut button{min-width:max-content;flex-shrink:0}";
  document.head.appendChild(style);

  document.documentElement.lang = "ru";
  start();
})();
