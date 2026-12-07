/* AegisCore · Scanner UI primitives */
(function () {
  "use strict";

  const LS_DENSITY = "aegis.scanner.density";
  const LS_REFRESH = "aegis.scanner.autorefresh";

  const esc = (s) => String(s == null ? "" : s)
    .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;").replace(/'/g, "&#39;");

  function fmtDate(v) {
    if (!v) return "—";
    const d = new Date(v);
    if (isNaN(d.getTime())) return "—";
    return d.toLocaleString("ru-RU", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" });
  }
  function fmtTime(v) {
    if (!v) return "—";
    const d = new Date(v);
    if (isNaN(d.getTime())) return "—";
    return d.toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
  }
  function duration(a, b) {
    if (!a) return "—";
    const s = new Date(a).getTime();
    const e = b ? new Date(b).getTime() : Date.now();
    if (isNaN(s) || isNaN(e) || e < s) return "—";
    const sec = Math.round((e - s) / 1000);
    if (sec < 60) return sec + " с";
    const m = Math.floor(sec / 60);
    return m + " мин " + (sec % 60) + " с";
  }

  function status(s) {
    const k = String(s || "").toUpperCase();
    if (k === "COMPLETED") return { cls: "scn-pill--ok", icon: "fa-circle-check", label: "Завершено" };
    if (k === "RUNNING") return { cls: "scn-pill--run", icon: "fa-circle", label: "В работе" };
    if (k === "FAILED") return { cls: "scn-pill--bad", icon: "fa-circle-xmark", label: "Ошибка" };
    if (k === "PENDING") return { cls: "scn-pill--warn", icon: "fa-clock", label: "Ожидает" };
    if (k === "CANCELLED") return { cls: "scn-pill--mute", icon: "fa-ban", label: "Отменено" };
    return { cls: "scn-pill--mute", icon: "fa-circle-question", label: s || "—" };
  }

  function sev(s) {
    const k = String(s || "").toLowerCase();
    if (k.indexOf("крит") >= 0 || k === "critical") return { cls: "scn-sev--crit", label: "Критический", rank: 4 };
    if (k.indexOf("выс") >= 0 || k === "high") return { cls: "scn-sev--high", label: "Высокий", rank: 3 };
    if (k.indexOf("сред") >= 0 || k === "medium") return { cls: "scn-sev--med", label: "Средний", rank: 2 };
    if (k.indexOf("низ") >= 0 || k === "low") return { cls: "scn-sev--low", label: "Низкий", rank: 1 };
    return { cls: "scn-sev--low", label: s || "—", rank: 0 };
  }

  function cvssHtml(v) {
    const n = Math.max(0, Math.min(10, Number(v) || 0));
    return '<div class="scn-cvss"><div class="scn-cvss__bar"><div class="scn-cvss__fill" style="width:' +
      (n * 10) + '%"></div></div><span class="scn-cvss__val">' + n.toFixed(1) + "</span></div>";
  }

  /* ---------- toasts ---------- */
  function toastHost() {
    let h = document.getElementById("scnToasts");
    if (!h) { h = document.createElement("div"); h.id = "scnToasts"; h.className = "scn-toasts"; document.body.appendChild(h); }
    return h;
  }
  function toast(msg, kind) {
    const map = { ok: "fa-circle-check", warn: "fa-triangle-exclamation", bad: "fa-circle-exclamation", info: "fa-circle-info" };
    const k = kind || "info";
    const el = document.createElement("div");
    el.className = "scn-toast scn-toast--" + k;
    el.innerHTML = '<i class="fas ' + (map[k] || map.info) + ' scn-toast__ico"></i>' +
      '<div class="scn-toast__msg">' + esc(msg) + "</div>" +
      '<button class="scn-toast__x" type="button" aria-label="Закрыть"><i class="fas fa-xmark"></i></button>';
    const kill = () => { el.classList.add("is-out"); setTimeout(() => el.remove(), 260); };
    el.querySelector(".scn-toast__x").addEventListener("click", kill);
    toastHost().appendChild(el);
    setTimeout(kill, 5200);
  }

  /* ---------- api ---------- */
  async function api(url, opts) {
    const o = Object.assign({ headers: { "Accept": "application/json" }, credentials: "same-origin" }, opts || {});
    const res = await fetch(url, o);
    if (res.status === 401 || res.redirected) { location.href = "/login"; throw new Error("Требуется авторизация"); }
    const text = await res.text();
    let data = null;
    try { data = text ? JSON.parse(text) : null; } catch (e) { data = null; }
    if (!res.ok) throw new Error((data && (data.error || data.title)) || ("HTTP " + res.status));
    return data;
  }
  function postForm(url, obj) {
    const body = new URLSearchParams();
    Object.keys(obj || {}).forEach(k => body.append(k, obj[k]));
    return api(url, { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded", "Accept": "application/json" }, body: body.toString() });
  }

  /* ---------- drawer ---------- */
  function drawerEls() {
    let scrim = document.getElementById("scnScrim");
    let dr = document.getElementById("scnDrawer");
    if (!scrim) { scrim = document.createElement("div"); scrim.id = "scnScrim"; scrim.className = "scn-scrim"; document.body.appendChild(scrim); }
    if (!dr) {
      dr = document.createElement("aside"); dr.id = "scnDrawer"; dr.className = "scn-drawer"; dr.setAttribute("aria-hidden", "true");
      dr.innerHTML = '<div class="scn-drawer__head"><div><h3 id="scnDrawerTitle"></h3><p id="scnDrawerSub"></p></div>' +
        '<button class="scn-drawer__close" type="button" aria-label="Закрыть"><i class="fas fa-xmark"></i></button></div>' +
        '<div class="scn-drawer__body" id="scnDrawerBody"></div><div class="scn-drawer__foot" id="scnDrawerFoot"></div>';
      document.body.appendChild(dr);
    }
    return { scrim, dr };
  }
  function openDrawer(title, sub, bodyHtml, footHtml) {
    const { scrim, dr } = drawerEls();
    dr.querySelector("#scnDrawerTitle").textContent = title || "";
    dr.querySelector("#scnDrawerSub").textContent = sub || "";
    dr.querySelector("#scnDrawerBody").innerHTML = bodyHtml || "";
    dr.querySelector("#scnDrawerFoot").innerHTML = footHtml || "";
    scrim.classList.add("is-open");
    dr.classList.add("is-open");
    dr.setAttribute("aria-hidden", "false");
    document.body.style.overflow = "hidden";
    dr.querySelector(".scn-drawer__close").focus();
  }
  function closeDrawer() {
    const { scrim, dr } = drawerEls();
    scrim.classList.remove("is-open");
    dr.classList.remove("is-open");
    dr.setAttribute("aria-hidden", "true");
    document.body.style.overflow = "";
  }
  function skeleton(title, sub) {
    openDrawer(title, sub, '<div class="scn-skel"><span></span><span></span><span></span><span></span><span></span></div>', "");
  }

  async function jobDrawer(jobId) {
    skeleton(jobId, "Загрузка результатов сканирования…");
    let d;
    try { d = await api("/api/scanner/job/" + encodeURIComponent(jobId)); }
    catch (e) { openDrawer(jobId, "Ошибка", '<div class="scn-note scn-note--bad">' + esc(e.message) + "</div>", ""); return; }
    const j = d.job || {}, results = d.results || [];
    const st = status(j.status);
    let html = '<div class="scn-meta">' +
      meta("Статус", '<span class="scn-pill ' + st.cls + '"><i class="fas ' + st.icon + '"></i>' + st.label + "</span>") +
      meta("Профиль", esc(j.scanMode || "—")) +
      meta("Цель", esc(j.name || "—")) +
      meta("Портов проверено", String(j.portsScanned == null ? "—" : j.portsScanned)) +
      meta("Найдено", String(j.vulnerabilitiesFound == null ? "—" : j.vulnerabilitiesFound)) +
      meta("Длительность", duration(j.startedAt || j.createdAt, j.completedAt)) +
      meta("Начало", fmtDate(j.startedAt || j.createdAt)) +
      meta("Завершение", fmtDate(j.completedAt)) +
      "</div>";
    if (j.errorMessage) html += '<div class="scn-note scn-note--bad">' + esc(j.errorMessage) + "</div>";
    html += '<div class="scn-section-title"><i class="fas fa-network-wired"></i> Обнаруженные сервисы (' + results.length + ")</div>";
    if (!results.length) {
      html += '<div class="scn-note">Открытых портов не обнаружено либо результаты ещё не сохранены.</div>';
    } else {
      html += '<table class="scn-ports"><thead><tr><th>Порт</th><th>Сервис</th><th>Продукт</th><th>Риск</th></tr></thead><tbody>';
      results.forEach(r => {
        const s = sev(r.fstecSeverity);
        html += "<tr><td><span class='scn-port'>" + esc(r.port) + "</span><span class='scn-sub'>" + esc(r.protocol || "TCP") + "</span></td>" +
          "<td class='scn-strong'>" + esc(r.service || "—") + "</td>" +
          "<td>" + esc(r.product || "—") + "<span class='scn-sub'>" + esc(r.host || "") + "</span></td>" +
          "<td><span class='scn-sev " + s.cls + "'>" + s.label + "</span></td></tr>";
      });
      html += "</tbody></table>";
      const risky = results.filter(r => sev(r.fstecSeverity).rank >= 3);
      if (risky.length) {
        html += '<div class="scn-section-title"><i class="fas fa-shield-halved"></i> Рекомендации</div>';
        risky.slice(0, 6).forEach(r => {
          html += '<div class="scn-note scn-note--bad" style="margin-bottom:8px"><b>Порт ' + esc(r.port) + " · " + esc(r.service || "") +
            "</b><br>" + esc(r.remediation || r.fstecDescription || "Ограничьте доступ к сервису.") + "</div>";
        });
      }
    }
    const foot = '<a class="scn-btn scn-btn--sm scn-btn--link" href="/scanner/report/pdf?scanRunId=' + encodeURIComponent(jobId) +
      '" target="_blank" rel="noopener"><i class="fas fa-file-pdf"></i> PDF по скану</a>' +
      '<button class="scn-btn scn-btn--sm scn-btn--ghost" type="button" data-copy="' + esc(jobId) + '"><i class="fas fa-copy"></i> Копировать Job ID</button>';
    openDrawer(jobId, j.name || "", html, foot);
    const cp = document.querySelector("#scnDrawerFoot [data-copy]");
    if (cp) cp.addEventListener("click", () => copy(cp.getAttribute("data-copy")));
  }

  function meta(k, v) {
    return '<div class="scn-meta__item"><div class="scn-meta__k">' + esc(k) + '</div><div class="scn-meta__v">' + v + "</div></div>";
  }

  function vulnDrawer(v) {
    const s = sev(v.severity);
    const html = '<div class="scn-meta">' +
      meta("BDU", esc(v.bduId || "—")) + meta("CVE", esc(v.cveId || "—")) +
      meta("Критичность", '<span class="scn-sev ' + s.cls + '">' + s.label + "</span>") +
      meta("CVSS", cvssHtml(v.cvss)) +
      meta("Продукт", esc(v.product || "—")) + meta("Производитель", esc(v.vendor || "—")) +
      meta("Версия", esc(v.version || "не указана")) + meta("Опубликовано", fmtDate(v.publishedDate)) +
      "</div>" +
      '<div class="scn-section-title"><i class="fas fa-align-left"></i> Описание</div>' +
      '<div class="scn-note">' + esc(v.description || "Описание отсутствует.") + "</div>" +
      (v.remediation ? '<div class="scn-section-title"><i class="fas fa-screwdriver-wrench"></i> Устранение</div><div class="scn-note scn-note--ok">' + esc(v.remediation) + "</div>" : "") +
      (v.requirements ? '<div class="scn-section-title"><i class="fas fa-scale-balanced"></i> Требования</div><div class="scn-note">' + esc(v.requirements) + "</div>" : "");
    openDrawer(v.title || v.bduId || "Уязвимость", (v.product || "") + (v.vendor ? " · " + v.vendor : ""), html,
      '<a class="scn-btn scn-btn--sm scn-btn--ghost" href="/scanner/bdu"><i class="fas fa-server"></i> Активы и БДУ</a>');
  }

  function copy(text) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(() => toast("Скопировано: " + text, "ok")).catch(() => toast("Не удалось скопировать", "warn"));
    } else {
      const ta = document.createElement("textarea");
      ta.value = text; document.body.appendChild(ta); ta.select();
      try { document.execCommand("copy"); toast("Скопировано: " + text, "ok"); } catch (e) { toast("Не удалось скопировать", "warn"); }
      ta.remove();
    }
  }

  /* ---------- csv ---------- */
  function csv(filename, headers, rows) {
    const q = (v) => '"' + String(v == null ? "" : v).replace(/"/g, '""') + '"';
    const lines = [headers.map(q).join(";")];
    rows.forEach(r => lines.push(r.map(q).join(";")));
    const blob = new Blob(["\uFEFF" + lines.join("\r\n")], { type: "text/csv;charset=utf-8" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob); a.download = filename;
    document.body.appendChild(a); a.click();
    setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 400);
    toast("Экспортировано строк: " + rows.length, "ok");
  }

  /* ---------- tabs ---------- */
  function tabs(root, onChange) {
    const bar = root.querySelector(".scn-tabs");
    if (!bar) return;
    const ink = bar.querySelector(".scn-tabs__ink");
    const btns = Array.prototype.slice.call(bar.querySelectorAll(".scn-tab"));
    function move(btn) {
      if (!ink || !btn) return;
      ink.style.width = btn.offsetWidth + "px";
      ink.style.transform = "translateX(" + (btn.offsetLeft - 5) + "px)";
    }
    function activate(name, fire) {
      btns.forEach(b => {
        const on = b.dataset.tab === name;
        b.classList.toggle("is-active", on);
        b.setAttribute("aria-selected", on ? "true" : "false");
        if (on) move(b);
      });
      root.querySelectorAll(".scn-panel").forEach(p => p.classList.toggle("is-active", p.id === "panel-" + name));
      if (fire && typeof onChange === "function") onChange(name);
    }
    btns.forEach(b => b.addEventListener("click", () => activate(b.dataset.tab, true)));
    const first = bar.querySelector(".scn-tab.is-active") || btns[0];
    requestAnimationFrame(() => move(first));
    window.addEventListener("resize", () => move(bar.querySelector(".scn-tab.is-active")));
    return { activate };
  }

  /* ---------- density / autorefresh ---------- */
  function density(root, toggle) {
    const apply = (compact) => {
      root.classList.toggle("is-compact", compact);
      if (toggle) toggle.checked = compact;
      try { localStorage.setItem(LS_DENSITY, compact ? "1" : "0"); } catch (e) {}
    };
    let saved = "0";
    try { saved = localStorage.getItem(LS_DENSITY) || "0"; } catch (e) {}
    apply(saved === "1");
    if (toggle) toggle.addEventListener("change", () => apply(toggle.checked));
  }
  function refreshPref() { try { return localStorage.getItem(LS_REFRESH) === "1"; } catch (e) { return false; } }
  function setRefreshPref(v) { try { localStorage.setItem(LS_REFRESH, v ? "1" : "0"); } catch (e) {} }

  /* ---------- clock ---------- */
  function clock(el) {
    if (!el) return;
    const tick = () => { el.textContent = new Date().toLocaleTimeString("ru-RU"); };
    tick(); setInterval(tick, 1000);
  }

  function countUp(el, to) {
    if (!el) return;
    const from = Number(el.dataset.v || 0), target = Number(to) || 0;
    el.dataset.v = target;
    if (from === target) { el.textContent = target.toLocaleString("ru-RU"); return; }
    const t0 = performance.now(), dur = 520;
    const step = (t) => {
      const p = Math.min(1, (t - t0) / dur);
      const e = 1 - Math.pow(1 - p, 3);
      el.textContent = Math.round(from + (target - from) * e).toLocaleString("ru-RU");
      if (p < 1) requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
  }

  function spark(el, values) {
    if (!el) return;
    const max = Math.max.apply(null, values.concat([1]));
    el.innerHTML = values.map(v => '<span style="height:' + Math.max(8, (v / max) * 100) + '%"></span>').join("");
  }

  /* ---------- global ---------- */
  document.addEventListener("click", (e) => {
    if (e.target.closest(".scn-drawer__close") || e.target.id === "scnScrim") closeDrawer();
  });
  document.addEventListener("keydown", (e) => { if (e.key === "Escape") closeDrawer(); });

  window.ScannerUI = {
    esc, fmtDate, fmtTime, duration, status, sev, cvssHtml, meta,
    toast, api, postForm, openDrawer, closeDrawer, jobDrawer, vulnDrawer,
    copy, csv, tabs, density, refreshPref, setRefreshPref, clock, countUp, spark
  };
})();