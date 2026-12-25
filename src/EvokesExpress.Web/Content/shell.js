// The left menu and the account menu. Every link works without this file; it only adds opening and closing.
(function () {
    "use strict";
    var button = document.querySelector("[data-menu]");
    var rail = document.getElementById("eo-rail");
    var profile = document.querySelector(".eo-profile");

    if (button && rail) {
        var narrow = window.matchMedia("(max-width: 1099px)");
        var closed = false;
        var show = function (visible) {
            if (!visible && rail.contains(document.activeElement)) { button.focus(); }
            rail.hidden = !visible;
            button.setAttribute("aria-expanded", String(visible));
            document.body.classList.toggle("eo-wide", !visible);
        };
        var adapt = function () { show(!narrow.matches && !closed); };
        button.hidden = false;
        adapt();
        narrow.addEventListener("change", adapt);
        button.addEventListener("click", function () {
            show(rail.hidden);
            if (!narrow.matches) { closed = rail.hidden; }
            else if (!rail.hidden) { rail.querySelector("a").focus(); }
        });
        document.addEventListener("keydown", function (event) {
            if (event.key === "Escape" && narrow.matches && !rail.hidden) { show(false); button.focus(); }
        });
    }
    // A second click must not save the same thing twice.
    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (form.method !== "post" || event.defaultPrevented) { return; }
        if (form.dataset.sent) { event.preventDefault(); }
        form.dataset.sent = "yes";
    });
    window.addEventListener("pageshow", function () { document.querySelectorAll("form[data-sent]").forEach(function (form) { delete form.dataset.sent; }); });
    if (profile) {
        document.addEventListener("click", function (event) { if (!profile.contains(event.target)) { profile.open = false; } });
        document.addEventListener("keydown", function (event) { if (event.key === "Escape") { profile.open = false; } });
    }
})();
