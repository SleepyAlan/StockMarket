// Submit once: a form marked data-submit-once, such as a money form, can't be sent twice by a double-click or a second
// Enter. Without JavaScript the form still works; it just loses this protection.
(() => {
    const setDisabled = (form, disabled) => {
        for (const button of form.querySelectorAll("button[type=submit]")) {
            button.disabled = disabled;
        }
    };

    // On submit, not on click: some browsers cancel the submit of a button disabled while it's being clicked
    document.addEventListener("submit", (event) => {
        if (event.target.matches("form[data-submit-once]")) {
            setDisabled(event.target, true);
        }
    });

    // Going back can restore the page as it was left, with the button still disabled
    window.addEventListener("pageshow", () => {
        for (const form of document.querySelectorAll("form[data-submit-once]")) {
            setDisabled(form, false);
        }
    });
})();
