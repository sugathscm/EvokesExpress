// Light or dark. Runs before the page is drawn, so the wrong theme never flashes. Dark unless the person chose light.
(function () {
    "use strict";
    var root = document.documentElement;
    var store = "evokes.express.theme";
    try { if (localStorage.getItem(store) === "light") { root.setAttribute("data-theme", "light"); } } catch (e) { /* storage is blocked */ }
    document.addEventListener("click", function (event) {
        if (!event.target.closest("[data-theme-toggle]")) { return; }
        var next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
        root.setAttribute("data-theme", next);
        try { localStorage.setItem(store, next); } catch (e) { /* the choice holds for this page only */ }
    });
})();
