// The top bar of the public pages. On narrow screens its three links are a menu that the browser opens and closes
// by itself (popover). One thing the browser does not do: close the menu once a link in it was followed. Without this,
// the menu would stay open over the page after a jump to a section of the same page or after a change of page that
// keeps the bar in place.
(function () {
    "use strict";

    document.addEventListener("click", function (event) {
        var link = event.target instanceof Element ? event.target.closest(".lp-nav .midnav a") : null;
        if (!link) return;
        var menu = link.closest(".midnav");
        if (menu && typeof menu.hidePopover === "function" && menu.matches(":popover-open")) menu.hidePopover();
    });
})();
