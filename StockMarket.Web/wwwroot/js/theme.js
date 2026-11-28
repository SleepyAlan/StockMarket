(() => {
    const root = document.documentElement;
    const btn = document.getElementById("theme-toggle");
    if (!btn) return;

    const sync = () => btn.setAttribute("aria-pressed", String(root.dataset.bsTheme === "dark"));
    sync();

    btn.addEventListener("click", () => {
        const next = root.dataset.bsTheme === "dark" ? "light" : "dark";
        root.dataset.bsTheme = next;
        try { localStorage.setItem("theme", next); } catch { }
        sync();
    });

    // Follow the OS only while the person hasn't made a choice
    matchMedia("(prefers-color-scheme: dark)").addEventListener("change", (e) => {
        let saved;
        try { saved = localStorage.getItem("theme"); } catch { }
        if (!saved) {
            root.dataset.bsTheme = e.matches ? "dark" : "light";
            sync();
        }
    });
})();