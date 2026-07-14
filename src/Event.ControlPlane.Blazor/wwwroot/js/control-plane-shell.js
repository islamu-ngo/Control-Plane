// ABOUTME: Manages reconnect focus and explicit reload actions for the Interactive Server shell.
// ABOUTME: Never retries or replays a fleet mutation when circuit state is lost.

(() => {
    const modal = document.getElementById("components-reconnect-modal");
    const panel = modal?.querySelector(".cp-reconnect__panel");
    const applicationShell = document.getElementById("cp-application-shell");
    if (!(modal instanceof HTMLElement)
        || !(panel instanceof HTMLElement)
        || !(applicationShell instanceof HTMLElement)) {
        return;
    }

    let previousFocus = null;
    let state = "";
    const currentStateElement = () => state
        ? modal.querySelector(`.cp-reconnect__${state}`)
        : null;
    const focusCurrentState = () => {
        const stateElement = currentStateElement();
        const reload = stateElement?.querySelector("[data-cp-reload]");
        (reload instanceof HTMLElement ? reload : panel).focus({ preventScroll: true });
    };
    const update = () => {
        const nextState = modal.classList.contains("components-reconnect-rejected")
            ? "rejected"
            : modal.classList.contains("components-reconnect-failed")
                ? "failed"
                : modal.classList.contains("components-reconnect-show")
                    ? "connecting"
                    : "";
        if (nextState && nextState !== state) {
            previousFocus ??= document.activeElement instanceof HTMLElement ? document.activeElement : null;
            state = nextState;
            applicationShell.inert = true;
            applicationShell.setAttribute("aria-hidden", "true");
            modal.setAttribute("aria-hidden", "false");
            focusCurrentState();
            return;
        }

        if (!nextState && state) {
            state = "";
            applicationShell.inert = false;
            applicationShell.removeAttribute("aria-hidden");
            modal.setAttribute("aria-hidden", "true");
            if (previousFocus?.isConnected) {
                previousFocus.focus({ preventScroll: true });
            }

            previousFocus = null;
        }

        state = nextState;
    };

    document.addEventListener("keydown", event => {
        if (event.key !== "Tab" || !state) {
            return;
        }

        const stateElement = currentStateElement();
        const focusable = stateElement instanceof HTMLElement
            ? Array.from(stateElement.querySelectorAll("button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex='-1'])"))
                .filter(element => element instanceof HTMLElement && !element.hidden)
            : [];
        if (focusable.length === 0) {
            event.preventDefault();
            panel.focus({ preventScroll: true });
            return;
        }

        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (!(stateElement instanceof HTMLElement)
            || !stateElement.contains(document.activeElement)
            || document.activeElement === panel) {
            event.preventDefault();
            (event.shiftKey ? last : first).focus({ preventScroll: true });
        } else if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus({ preventScroll: true });
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus({ preventScroll: true });
        }
    });

    modal.querySelectorAll("[data-cp-reload]").forEach(button => {
        button.addEventListener("click", () => window.location.reload());
    });
    new MutationObserver(update).observe(modal, { attributes: true, attributeFilter: ["class"] });
    update();
})();
