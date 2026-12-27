/*!
 * Cities: Skylines II UI Module
 * Id: FraggnAUT.Torches
 * Author: FraggnAUT
 * Version: 1.2.0
 * Dependencies:
 */
const group = "FraggnAUT.Torches";
const React = window.React;
const api = window["cs2/api"];
const mode = api.bindValue(group, "mode", -1);
const color = api.bindValue(group, "color", 0);
const brightness = api.bindValue(group, "brightness", 100);
const token = api.bindValue(group, "selectionToken", 0);
const names = ["Always On", "Always Off", "Automatic"];

// Value zero follows the material. Pack hue and saturation into a single
// selection-bound event so one drag cannot overwrite a newer selection.
function unpack(value) {
    return value > 0 ? [Math.floor((value - 1) / 101), (value - 1) % 101] : [29, 73];
}

function hueColor(hue) {
    const m = Math.round(255 * (1 - Math.abs(hue % 120 - 60) / 60));
    const colors = [[255,m,0], [m,255,0], [0,255,m], [0,m,255], [m,0,255], [255,0,m]];
    return "rgb(" + colors[Math.floor(hue / 60) % 6].join(",") + ")";
}

const spectrum = "linear-gradient(to right, #ff0000, #ffff00, #00ff00, #00ffff, #0000ff, #ff00ff, #ff0000)";

function LightControls({ value, level, selection }) {
    const [drag, setDrag] = React.useState(null);
    const cleanup = React.useRef(null);
    const shown = drag && !drag.light ? drag.value : value;
    const percent = drag && drag.light ? drag.value : level;
    const [hue, saturation] = unpack(shown);
    const setColor = packed => api.trigger(group, "setColor", packed, selection);
    const setBrightness = next => api.trigger(group, "setBrightness", next, selection);
    React.useEffect(() => () => { if (cleanup.current) cleanup.current(); }, []);

    function slider(label, val, limit, background, pack, light = false) {
        const send = light ? setBrightness : setColor;
        function start(event) {
            if (event.button !== 0) return;
            event.stopPropagation();
            event.preventDefault();
            const rect = event.currentTarget.getBoundingClientRect();
            if (!(rect.width > 0)) return;
            if (cleanup.current) cleanup.current();
            let last = -1;
            let sent = -1;
            let nextUpdate = 0;
            function move(e) {
                if (!Number.isFinite(e.clientX)) return;
                const f = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
                last = pack(Math.round(f * limit));
                setDrag({ light, value: last });
                const now = Date.now();
                if (now >= nextUpdate && sent !== last) {
                    send(last);
                    sent = last;
                    nextUpdate = now + 90;
                }
            }
            function remove() {
                window.removeEventListener("mousemove", move);
                window.removeEventListener("mouseup", finish);
                window.removeEventListener("blur", finish);
                cleanup.current = null;
            }
            function finish(e) {
                // In a slow frame mouseup may arrive without a last mousemove.
                if (e && e.type === "mouseup") move(e);
                remove();
                if (last !== -1 && last !== sent) send(last);
                setDrag(null);
            }
            cleanup.current = remove;
            window.addEventListener("mousemove", move);
            window.addEventListener("mouseup", finish);
            window.addEventListener("blur", finish);
            move(event);
        }
        return React.createElement("div", {
            style: { display: "flex", flexDirection: "row", alignItems: "center", marginTop: "5px" }
        },
        React.createElement("div", { style: { fontSize: "14px", width: "80px" } }, label),
        React.createElement("div", {
            role: "slider", tabIndex: 0, "aria-label": label, "aria-valuemin": 0,
            "aria-valuemax": limit, "aria-valuenow": val, onMouseDown: start,
            "aria-valuetext": light ? val + "%" : undefined,
            title: light ? "Light only. 0% keeps the flame, 100% is the original brightness." : label,
            onKeyDown: e => {
                if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(e.key)) return;
                e.preventDefault();
                e.stopPropagation();
                const next = e.key === "Home" ? 0 : e.key === "End" ? limit : val + (e.key === "ArrowRight" ? 1 : -1);
                send(pack(Math.min(limit, Math.max(0, next))));
            },
            style: { position: "relative", width: light ? "158px" : "220px", height: "23px" }
        },
        React.createElement("div", { style: {
            position: "absolute", top: "4px", width: "100%", height: "15px",
            background, borderRadius: "4px", pointerEvents: "none"
        }}),
        light && React.createElement("div", { style: {
            position: "absolute", left: "50%", top: "2px", width: "2px", height: "19px",
            backgroundColor: "#ffffff", pointerEvents: "none"
        }}),
        React.createElement("div", { style: {
            position: "absolute", top: "0px", left: (100 * val / limit) + "%",
            marginLeft: "-5px", width: "10px", height: "23px", borderRadius: "4px",
            backgroundColor: "#142431", border: "2px solid #ffffff", pointerEvents: "none"
        }})),
        light && React.createElement("button", {
            type: "button", title: "Reset brightness to 100%", disabled: percent === 100,
            "aria-label": "Reset brightness to 100%",
            onClick: event => { event.stopPropagation(); setBrightness(100); },
            style: {
                width: "52px", height: "24px", marginLeft: "10px", padding: "0px",
                fontSize: "14px", color: "#fff2c6", backgroundColor: "#344451",
                border: "1px solid #698292", borderRadius: "4px"
            }
        }, percent + "%"));
    }
    return React.createElement("div", { style: { marginTop: "10px" } },
        React.createElement("div", {
            style: { display: "flex", flexDirection: "row", alignItems: "center", justifyContent: "space-between" }
        },
        React.createElement("div", { style: { fontWeight: "bold" } }, "Flame and light"),
        React.createElement("button", {
            type: "button", disabled: shown === 0,
            title: "Use the original torch color or Recolor",
            onClick: event => { event.stopPropagation(); setColor(0); },
            style: { fontSize: "14px", color: shown === 0 ? "#fff2c6" : "#eaf3f8",
                backgroundColor: shown === 0 ? "#48677d" : "#344451",
                padding: "3px 9px", border: "1px solid #698292", borderRadius: "4px" }
        }, "Default")),
        slider("Hue", hue, 360, spectrum, next => 1 + next * 101 + saturation),
        slider("Saturation", saturation, 100, "linear-gradient(to right, #ffffff, " + hueColor(hue) + ")",
            next => 1 + hue * 101 + next),
        slider("Brightness", percent, 200, "linear-gradient(to right, #253440, #f8b54c, #fffbe4)",
            next => next, true));
}
function TorchModePanel() {
    const current = api.useValue(mode);
    const setting = api.useValue(color);
    const level = api.useValue(brightness);
    const selection = api.useValue(token);
    if (current < 0 || current >= names.length) return null;

    return React.createElement("div", {
        style: {
            position: "absolute", left: "50%", top: "10%", transform: "translateX(-50%)",
            backgroundColor: "rgba(25, 34, 43, 0.96)", color: "#eaf3f8",
            border: "1px solid #7595a5", borderRadius: "6px", padding: "12px",
            fontSize: "16px", display: "flex", flexDirection: "column",
            pointerEvents: "auto", zIndex: 100
        }
    },
    React.createElement("div", { style: { fontWeight: "bold", marginBottom: "7px" } }, "Torch lighting"),
    React.createElement("div", { style: { display: "flex", flexDirection: "row" } },
        ...names.map((label, index) => React.createElement("button", {
            key: label, type: "button", disabled: current === index,
            title: index === 2 ? "Burns at night and extinguishes at dawn" : label,
            onClick: (event) => {
                event.stopPropagation();
                api.trigger(group, "setMode", index, selection);
            },
            style: {
                color: current === index ? "#fff2c6" : "#eaf3f8",
                backgroundColor: current === index ? "#48677d" : "#344451",
                border: "1px solid #698292", borderRadius: "4px", padding: "7px 12px",
                marginRight: index < 2 ? "4px" : "0px", fontSize: "16px"
            }
        }, label))
    ),
    React.createElement(LightControls, { key: selection, selection, value: setting, level }));
}

function register(registry) {
    registry.append("Game", TorchModePanel);
    console.log("FraggnAUT Torches: mode panel registered");
}
export const hasCSS = false;
export default register;
