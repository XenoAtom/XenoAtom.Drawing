(function () {
  var root = document.documentElement, key = "drawing-stack-theme", saved = null;
  try { saved = localStorage.getItem(key); } catch (e) {}
  var dark = saved ? saved === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches;
  function apply() { if (saved !== null) root.setAttribute("data-theme", dark ? "dark" : "light"); }
  apply();
  document.getElementById("theme").addEventListener("click", function () {
    dark = !dark; saved = "set"; apply();
    try { localStorage.setItem(key, dark ? "dark" : "light"); } catch (e) {}
  });

  var links = Array.prototype.slice.call(document.querySelectorAll("nav.toc ol a")), byId = {};
  links.forEach(function (a) { byId[a.getAttribute("href").slice(1)] = a; });
  if ("IntersectionObserver" in window) {
    var seen = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (!entry.isIntersecting) return;
        links.forEach(function (a) { a.removeAttribute("aria-current"); });
        var a = byId[entry.target.id];
        if (a) a.setAttribute("aria-current", "true");
      });
    }, { rootMargin: "-10% 0px -75% 0px" });
    document.querySelectorAll("main section[id]").forEach(function (s) { seen.observe(s); });
  }

  var tip = document.getElementById("tip-box");
  function show(bar, x, y) {
    tip.firstChild.textContent = bar.getAttribute("data-v");
    tip.lastChild.textContent = bar.getAttribute("data-t");
    tip.classList.add("on");
    var w = tip.offsetWidth, h = tip.offsetHeight;
    tip.style.left = Math.max(8, Math.min(x + 14, window.innerWidth - w - 8)) + "px";
    tip.style.top = Math.max(8, y - h - 12) + "px";
  }
  function hide() { tip.classList.remove("on"); }
  document.querySelectorAll(".bar").forEach(function (bar) {
    bar.addEventListener("pointermove", function (e) { show(bar, e.clientX, e.clientY); });
    bar.addEventListener("pointerleave", hide);
    bar.addEventListener("focus", function () { var r = bar.getBoundingClientRect(); show(bar, r.left + r.width / 2, r.top); });
    bar.addEventListener("blur", hide);
  });
})();
