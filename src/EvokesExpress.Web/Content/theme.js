// Light or dark, and the width of the left menu. Runs before the page is drawn, so nothing flashes.
// Pages for people who are signed in start dark. Public pages are always light.
(function () {
    "use strict";
    var root = document.documentElement;
    var store = "evokes.express.theme";
    var read = function (key) { try { return localStorage.getItem(key); } catch (e) { return null; } };
    root.setAttribute("data-ready", "");
    if (root.getAttribute("data-public") === "yes") { return; }
    if (read(store) === "light") { root.setAttribute("data-theme", "light"); }
    if (read("evokes.express.menu") === "mini") { root.setAttribute("data-menu", "mini"); }
    document.addEventListener("click", function (event) {
        if (!event.target.closest("[data-theme-toggle]")) { return; }
        var next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
        root.setAttribute("data-theme", next);
        try { localStorage.setItem(store, next); } catch (e) { /* the choice holds for this page only */ }
    });
})();
