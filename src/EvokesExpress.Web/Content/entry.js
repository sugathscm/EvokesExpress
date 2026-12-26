// The sign-in page. It works without this file; this adds the greetings, the clock and showing the password.
(function () {
    "use strict";
    var hello = document.querySelector("[data-hello]");
    var clock = document.querySelector("[data-clock]");
    var arrows = document.querySelector(".arrows");
    var greetings = [["Ayubowan", "si-Latn"], ["Vanakkam", "ta-Latn"], ["Welcome", "en"]];
    var at = 0;
    arrows.hidden = false;
    arrows.addEventListener("click", function (event) {
        var button = event.target.closest("[data-step]");
        if (!button) { return; }
        at = (at + greetings.length + Number(button.dataset.step)) % greetings.length;
        hello.textContent = greetings[at][0];
        hello.lang = greetings[at][1];
    });
    var tick = function () { clock.textContent = new Date().toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", timeZone: "Asia/Colombo" }); };
    tick();
    setInterval(tick, 15000);
    document.querySelectorAll("[data-reveal]").forEach(function (button) {
        var input = document.getElementById(button.getAttribute("aria-controls"));
        button.hidden = false;
        button.addEventListener("click", function () {
            var show = input.type === "password";
            input.type = show ? "text" : "password";
            button.textContent = show ? "Hide" : "Show";
            button.setAttribute("aria-label", show ? "Hide password" : "Show password");
            input.focus();
        });
        // Browsers must not remember the password as ordinary text.
        input.form.addEventListener("submit", function () { input.type = "password"; });
    });
})();
