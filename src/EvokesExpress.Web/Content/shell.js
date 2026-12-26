// The left menu and the account menu. Every link works without this file; it only adds opening and closing.
(function () {
    "use strict";
    var root = document.documentElement;
    var button = document.querySelector("[data-menu-button]");
    var rail = document.getElementById("eo-rail");
    var profile = document.querySelector(".eo-profile");
    var save = function (key, value) { try { localStorage.setItem(key, value); } catch (e) { /* storage is blocked */ } };

    if (button && rail) {
        // Wide screens switch between names and icons only. Small screens slide the menu in.
        var small = window.matchMedia("(max-width: 859px)");
        var isMini = function () { return root.getAttribute("data-menu") === "mini"; };
        var sync = function () { button.setAttribute("aria-expanded", String(small.matches ? document.body.classList.contains("eo-open") : !isMini())); };
        var slide = function (open) { document.body.classList.toggle("eo-open", open); sync(); };
        var mini = function (on) {
            if (on) { root.setAttribute("data-menu", "mini"); } else { root.removeAttribute("data-menu"); }
            save("evokes.express.menu", on ? "mini" : "wide");
            sync();
        };
        button.hidden = false;
        button.addEventListener("click", function () {
            if (!small.matches) { mini(!isMini()); return; }
            slide(!document.body.classList.contains("eo-open"));
            if (document.body.classList.contains("eo-open")) { rail.querySelector("a").focus(); }
        });
        small.addEventListener("change", function () { slide(false); });
        document.querySelector(".eo-shade").addEventListener("click", function () { slide(false); });
        document.addEventListener("keydown", function (event) {
            if (event.key === "Escape" && document.body.classList.contains("eo-open")) { slide(false); button.focus(); }
        });
        sync();

        // Sections that the person opened stay open on the next page.
        var groups = Array.prototype.slice.call(rail.querySelectorAll("details"));
        var names = [];
        try { names = JSON.parse(localStorage.getItem("evokes.express.open")) || []; } catch (e) { /* nothing saved */ }
        groups.forEach(function (group) {
            if (names.indexOf(group.dataset.name) >= 0) { group.open = true; }
            group.querySelector("summary").addEventListener("click", function (event) {
                if (isMini() && !small.matches) {
                    mini(false);
                    if (group.open) { event.preventDefault(); return; }
                }
                setTimeout(function () { save("evokes.express.open", JSON.stringify(groups.filter(function (g) { return g.open; }).map(function (g) { return g.dataset.name; }))); }, 0);
            });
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
