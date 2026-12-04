// Price history chart (5C.3). Draws daily bars from the card's data-url with Lightweight Charts and wires up the
// range, style and adjusted controls. It knows only that URL and the JSON it returns:
//   { currency, adjusted, provider, bars: [{ time: "2026-11-28", open, high, low, close, volume }] }
// so a later chart (Milestone 2's portfolio value) can reuse it with the same markup.
// Prices are only drawn here; money arithmetic stays on the server.
(() => {
    "use strict";

    const charts = window.LightweightCharts;

    document.querySelectorAll("[data-stock-chart]").forEach(setUp);

    function setUp(card) {
        const canvas = card.querySelector("[data-chart-canvas]");
        const status = card.querySelector("[data-chart-status]");
        const note = card.querySelector("[data-chart-note]");
        const summary = card.querySelector("[data-chart-summary]");
        const rangeInputs = [...card.querySelectorAll('input[name="chart-range"]')];
        const styleInputs = [...card.querySelectorAll('input[name="chart-style"]')];
        const adjustedInput = card.querySelector("#chart-adjusted");
        const url = card.dataset.url;

        if (!charts || !url || !canvas) {
            // The library didn't load, or the card has no data URL: say so rather than leave an empty box.
            showMessage("The price chart couldn't load. Refresh the page to try again.");
            return;
        }

        let colors = readColors();
        let series = null;
        let seriesStyle = null;
        let lastData = null;
        let inFlight = null; // the AbortController of the newest request

        const chart = charts.createChart(canvas, {
            autoSize: true,
            layout: {
                fontFamily: getComputedStyle(card).fontFamily,
                // The licence asks for a link to TradingView and this logo is that link; the site footer has the credit.
                attributionLogo: true
            },
            timeScale: { fixLeftEdge: true, fixRightEdge: true },
            // Leave the mouse wheel and vertical swipes to the page, so scrolling never gets stuck on the chart.
            // Dragging still pans; pinching or dragging an axis still zooms.
            handleScroll: { mouseWheel: false, vertTouchDrag: false },
            handleScale: { mouseWheel: false }
        });
        chart.applyOptions(themeOptions());

        // The controls render disabled, so they only work once this script is running.
        for (const input of [...rangeInputs, ...styleInputs, adjustedInput]) {
            if (input) input.disabled = false;
        }

        rangeInputs.forEach(input => input.addEventListener("change", load));
        adjustedInput?.addEventListener("change", load);
        // Line and candles draw the same bars, so switching style redraws without fetching.
        styleInputs.forEach(input => input.addEventListener("change", () => draw(lastData)));

        // theme.js switches data-bs-theme on <html>; repaint with the new palette.
        new MutationObserver(() => {
            colors = readColors();
            chart.applyOptions(themeOptions());
            series?.applyOptions(seriesColors(seriesStyle));
        }).observe(document.documentElement, { attributes: true, attributeFilter: ["data-bs-theme"] });

        load();

        async function load() {
            // Only the newest request may change the card. Aborting the older one also cancels it on the server.
            inFlight?.abort();
            const request = new AbortController();
            inFlight = request;
            showLoading();

            try {
                const response = await fetch(requestUrl(), {
                    headers: { Accept: "application/json" },
                    signal: request.signal
                });

                if (!response.ok) {
                    fail(await problemDetail(response));
                    return;
                }

                const data = await response.json();
                if (!Array.isArray(data?.bars)) {
                    throw new TypeError("The response has no bars.");
                }

                lastData = data;
                draw(data);
                describe(data);
                if (data.bars.length === 0) {
                    showMessage("No prices for this range.");
                } else {
                    clearStatus();
                }
            } catch (error) {
                if (error.name === "AbortError") return; // a newer request owns the card now
                fail();
            } finally {
                if (inFlight === request) {
                    inFlight = null;
                    canvas.classList.remove("opacity-50");
                }
            }
        }

        function fail(detail) {
            lastData = null;
            draw(null);
            describe(null);
            showError(detail || "The price history couldn't be loaded.");
        }

        function requestUrl() {
            const target = new URL(url, window.location.href);
            target.searchParams.set("range", checkedValue(rangeInputs) ?? "1M");
            if (adjustedInput) {
                target.searchParams.set("adjusted", adjustedInput.checked ? "true" : "false");
            }
            return target;
        }

        // Error bodies are ProblemDetails (RFC 9457). A 503's detail is written for people, so show it as it is.
        async function problemDetail(response) {
            if (response.status === 404) return "There's no price history for this listing.";
            if (!(response.headers.get("Content-Type") ?? "").includes("json")) return null;

            try {
                const problem = await response.json();
                return typeof problem?.detail === "string" ? problem.detail : null;
            } catch (error) {
                if (error.name === "AbortError") throw error;
                return null; // not JSON after all
            }
        }

        // Replaces the series when the style changed, then hands it the bars.
        function draw(data) {
            const style = checkedValue(styleInputs) ?? "line";
            if (series && seriesStyle !== style) {
                chart.removeSeries(series);
                series = null;
            }
            if (!series) {
                seriesStyle = style;
                series = chart.addSeries(
                    style === "candles" ? charts.CandlestickSeries : charts.LineSeries,
                    { ...seriesColors(style), priceLineVisible: false });
            }

            const bars = data?.bars ?? [];
            const decimals = priceDecimals(bars);
            series.applyOptions({
                priceFormat: { type: "price", precision: decimals, minMove: decimals === 4 ? 0.0001 : 0.01 }
            });
            // Lightweight Charts needs strictly ascending, unique times; the server already sends them that way.
            series.setData(style === "candles"
                ? bars.map(bar => ({ time: bar.time, open: bar.open, high: bar.high, low: bar.low, close: bar.close }))
                : bars.map(bar => ({ time: bar.time, value: bar.close })));
            chart.timeScale().fitContent();
        }

        // The footer note and the screen-reader summary describe what's drawn, so they change with the data.
        function describe(data) {
            if (note && data) {
                const adjustment = data.adjusted
                    ? "adjusted for splits and dividends"
                    : "not adjusted for splits or dividends";
                note.textContent = `Daily prices in ${data.currency} from ${data.provider}, ${adjustment}.`;
            }

            if (!summary) return;
            const bars = data?.bars ?? [];
            if (bars.length === 0) {
                summary.textContent = "";
                return;
            }
            const decimals = priceDecimals(bars);
            const first = bars[0];
            const last = bars[bars.length - 1];
            summary.textContent =
                `Daily closes from ${first.time} to ${last.time}, ` +
                `from ${first.close.toFixed(decimals)} to ${last.close.toFixed(decimals)} ${data.currency}.`;
        }

        // Colours come from the theme's CSS variables, so the chart follows Bootstrap's light and dark modes.
        function readColors() {
            const style = getComputedStyle(card);
            const read = (name, fallback) => style.getPropertyValue(name).trim() || fallback;
            return {
                background: style.backgroundColor, // the card's own fill, so the chart sits flush in it
                text: read("--bs-secondary-color", "#6c757d"),
                grid: read("--bs-border-color", "#dee2e6"),
                line: read("--bs-primary", "#0d6efd"),
                gain: read("--app-gain", "#198754"),
                loss: read("--app-loss", "#dc3545")
            };
        }

        function themeOptions() {
            return {
                layout: {
                    background: { type: charts.ColorType.Solid, color: colors.background },
                    textColor: colors.text
                },
                grid: { vertLines: { color: colors.grid }, horzLines: { color: colors.grid } },
                rightPriceScale: { borderColor: colors.grid },
                timeScale: { borderColor: colors.grid }
            };
        }

        function seriesColors(style) {
            return style === "candles"
                ? {
                    upColor: colors.gain, borderUpColor: colors.gain, wickUpColor: colors.gain,
                    downColor: colors.loss, borderDownColor: colors.loss, wickDownColor: colors.loss
                }
                : { color: colors.line, lineWidth: 2 };
        }

        function showLoading() {
            canvas.classList.add("opacity-50");
            const spinner = document.createElement("div");
            spinner.className = "spinner-border spinner-border-sm";
            const label = document.createElement("span");
            label.className = "visually-hidden";
            label.textContent = "Loading prices";
            spinner.append(label);
            setStatus(spinner);
        }

        function showMessage(text) {
            const message = document.createElement("p");
            message.className = "mb-0";
            message.textContent = text;
            setStatus(message);
        }

        function showError(text) {
            const alert = document.createElement("div");
            // pe-auto: the status layer ignores the mouse so the chart stays usable, but Retry has to be clickable.
            alert.className = "alert alert-warning d-flex flex-wrap align-items-center justify-content-center gap-2 mb-0 pe-auto";
            const message = document.createElement("span");
            message.textContent = text;
            const retry = document.createElement("button");
            retry.type = "button";
            retry.className = "btn btn-sm btn-outline-secondary";
            retry.textContent = "Retry";
            retry.addEventListener("click", load);
            alert.append(message, retry);
            setStatus(alert);
        }

        function clearStatus() {
            setStatus();
        }

        // Text goes in through textContent, never innerHTML, so a message from the server can't inject markup.
        function setStatus(...nodes) {
            status?.replaceChildren(...nodes);
        }
    }

    function checkedValue(inputs) {
        return inputs.find(input => input.checked)?.value;
    }

    // Sub-dollar listings trade in hundredths of a cent, which is also how MarketFormat shows them.
    function priceDecimals(bars) {
        return bars.some(bar => bar.low < 1) ? 4 : 2;
    }
})();
