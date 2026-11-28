// Checkout page (UI only): the payment options unlock once the terms are accepted,
// and "Proceed to Payment" enables once a payment method is chosen.
$(function () {
    "use strict";
    var $accept = $("#co-accept"), $methods = $("#co-methods"), $proceed = $("#co-proceed");

    function refresh() {
        var accepted = $accept.prop("checked");
        $methods.prop("disabled", !accepted);
        var hasMethod = $methods.find("input[name='payment-method']:checked").length > 0;
        $proceed.prop("disabled", !(accepted && hasMethod));
    }

    $accept.on("change", refresh);
    $methods.on("change", "input[name='payment-method']", refresh);
    refresh();
});
