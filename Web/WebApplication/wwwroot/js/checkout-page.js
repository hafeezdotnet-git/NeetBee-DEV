// Checkout page (UI only): the payment options unlock once the terms are accepted,
// and "Proceed to Payment" enables once a payment method is chosen. The notice says what is still needed.
$(function () {
    "use strict";
    var $accept = $("#co-accept"), $methods = $("#co-methods"), $proceed = $("#co-proceed");
    var $notice = $("#co-notice"), $noticeText = $("#co-notice-text");

    function refresh() {
        var accepted = $accept.prop("checked");
        $methods.prop("disabled", !accepted);
        var hasMethod = $methods.find("input[name='payment-method']:checked").length > 0;
        $proceed.prop("disabled", !(accepted && hasMethod));

        $notice.toggleClass("is-ok", accepted && hasMethod).toggleClass("is-next", accepted && !hasMethod);
        $noticeText.text(!accepted ? "Please accept the Terms and Conditions to proceed."
            : !hasMethod ? "Terms accepted. Now choose how you want to pay."
            : "All set. Click Proceed to Payment.");
    }

    $accept.on("change", refresh);
    $methods.on("change", "input[name='payment-method']", refresh);
    refresh();
});
