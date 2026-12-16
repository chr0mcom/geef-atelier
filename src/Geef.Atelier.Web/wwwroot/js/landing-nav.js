// The top bar of the public pages. On narrow screens its three links are a menu that the browser opens and closes
// by itself (popover). Two things the browser does not do: close the menu when the screen becomes wide, and close it
// once a link in it was followed. Without this, the menu would stay open over the page after a jump to a section of
// the same page or after a change of page that keeps the bar in place.
(function () {
    "use strict";

    document.addEventListener("click", function (event) {
        var link = event.target instanceof Element ? event.target.closest(".lp-nav .midnav a") : null;
        if (!link) return;
        close(link.closest(".midnav"));
    });

    function close(menu) {
        if (menu && typeof menu.hidePopover === "function" && menu.matches(":popover-open")) menu.hidePopover();
    }

    // From 901 px the links stand in the bar itself; a menu that was open before the screen was turned closes.
    window.matchMedia("(min-width: 901px)").addEventListener("change", function (event) {
        if (event.matches) close(document.querySelector(".lp-nav .midnav"));
    });
})();
