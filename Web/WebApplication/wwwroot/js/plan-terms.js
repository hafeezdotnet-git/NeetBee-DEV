// Plan purchase: the user must accept the Terms and Conditions before the payment button is enabled.
$(function () {
    "use strict";
    var names = { starter: "Starter", premium: "Premium", advance: "Advance" };
    var $m = $("#nb-terms"), $chk = $("#nb-terms-check"), $pay = $("#nb-terms-pay");
    var current = null;

    function open(plan) {
        current = plan;
        $m.find(".nb-terms-plan").text("Plan: " + (names[plan] || plan));
        $chk.prop("checked", false);
        $pay.prop("disabled", true);
        $m.find(".nb-terms-msg").text("");
        $m.prop("hidden", false);
        $("body").css("overflow", "hidden");
        $chk.trigger("focus");
    }
    function close() {
        $m.prop("hidden", true);
        $("body").css("overflow", "");
    }

    $(document).on("click", ".nb-pricing-plans .open-auth", function (e) {
        e.preventDefault();
        open($(this).data("plan"));
    });
    $chk.on("change", function () { $pay.prop("disabled", !this.checked); });
    $m.on("click", ".nb-terms-close, .nb-terms-cancel", close);
    $m.on("click", function (e) { if (e.target === this) close(); });
    $(document).on("keydown", function (e) { if (e.key === "Escape" && !$m.prop("hidden")) close(); });

    $pay.on("click", function () {
        if (!$chk.prop("checked")) return;
        if (typeof window.nbStartPayment === "function") {
            window.nbStartPayment(current);
        } else {
            $m.find(".nb-terms-msg").text("Payment is not connected yet.");
        }
    });
});
