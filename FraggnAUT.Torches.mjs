/*!
 * Cities: Skylines II UI Module
 * Id: FraggnAUT.Torches
 * Author: FraggnAUT
 * Version: 1.3.0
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
const areaModel = api.bindValue(group, "areaModel", "");
const placementModel = api.bindValue(group, "placementModel", "");
const cityCount = api.bindValue(group, "cityCount", -1);
const clipboard = api.bindValue(group, "clipboard", -1);
const placement = api.bindValue(group, "placement", -1);
const areaTicket = api.bindValue(group, "areaTicket", 0);
const areaStyle = api.bindValue(group, "areaStyle", -1);
const areaPoints = api.bindValue(group, "areaPoints", "");
const batchMessage = api.bindValue(group, "batchMessage", "");
const h = React.createElement;
const row = { display: "flex", flexDirection: "row", alignItems: "center" };
const spread = { ...row, justifyContent: "space-between" };
const surface = {
    position: "absolute", left: "50%", top: "10%", transform: "translateX(-50%)",
    backgroundColor: "rgba(25, 34, 43, 0.97)", color: "#eaf3f8",
    border: "1px solid #7595a5", borderRadius: "6px", padding: "12px",
    fontSize: "16px", display: "flex", flexDirection: "column", pointerEvents: "auto", zIndex: 100
};
const fields = ["Color", "Brightness", "Mode"];

function button(label, click, options = {}) {
    const { active, disabled, title, style, key, ariaLabel } = options;
    return h("button", {
        key: key || label, type: "button", title: title || label, disabled: !!disabled,
        "aria-pressed": active, "aria-label": ariaLabel, onMouseDown: e => e.stopPropagation(),
        onClick: e => { e.stopPropagation(); if (!disabled) click(); },
        style: {
            fontSize: "14px", padding: "5px 9px", borderRadius: "4px",
            color: disabled ? "#8c9ca9" : active ? "#ffffff" : "#eaf3f8",
            backgroundColor: active ? "#176d8e" : disabled ? "#24313d" : "#344451",
            border: "1px solid " + (active ? "#69d5f7" : disabled ? "#405262" : "#698292"),
            ...style
        }
    }, label);
}

function sample(value) {
    const [hue, saturation] = unpack(value);
    const channels = hueColor(hue).slice(4, -1).split(",").map(
        c => Math.round(255 + (Number(c) - 255) * saturation / 100));
    return "rgb(" + channels.join(",") + ")";
}

function summary(value, mask = value >>> 26) {
    const c = value & 65535;
    const values = [];
    if (mask & 1) values.push(c ? "Color" : "Default");
    if (mask & 2) values.push(((value >>> 16) & 255) + "%");
    if (mask & 4) values.push(names[(value >>> 24) & 3]);
    return h("div", { style: { ...row, fontSize: "14px", color: "#e6f4fb" } },
        (mask & 1) !== 0 && h("div", { style: {
            width: "14px", height: "14px", borderRadius: "7px", backgroundColor: sample(c),
            border: "1px solid #e1edf9", marginRight: "7px"
        }}), values.join("  /  "));
}

function placementBar(value, model) {
    return h("div", { style: { ...spread, marginTop: "8px", padding: "8px",
        border: "1px solid #4497ac", borderRadius: "4px", backgroundColor: "#153e50" } },
        h("div", null, h("div", {style: {fontWeight: "bold", marginBottom: "3px"}}, model === "All torches" ? "All new torches" : "New: " + model), summary(value)),
        button("\u00d7", () => api.trigger(group, "stopPlacement", value), {
            title: "Stop using these settings for new torches", ariaLabel: "Stop using these settings for new torches",
            style: { marginLeft: "14px", width: "32px", height: "32px", padding: "0px",
                fontSize: "25px", fontWeight: "bold", color: "#ff7878", backgroundColor: "#352733",
                border: "1px solid #aa545c" }
        }));
}

function modelTab(label, active, choose, title) {
    return button(label, choose, { active, title, style: {
        width: "156px", borderRadius: "0px", padding: "7px 0px", fontWeight: active ? "bold" : "normal",
        color: active ? "#91eaff" : "#c2d4df", backgroundColor: active ? "#153e50" : "#202d39",
        border: "0px", borderBottom: "3px solid " + (active ? "#69d5f7" : "#465966")
    }});
}

function BatchControls({ selection, mask, setMask, copied, preset, scope, setScope }) {
    function action(name, target = scope) { api.trigger(group, name, mask, target, selection); }
    return h("div", { style: { marginTop: "11px", borderTop: "1px solid #51616e", paddingTop: "9px" } },
        h("div", { style: { fontWeight: "bold", marginBottom: "6px" } }, "Settings to include"),
        h("div", {style: spread}, ...fields.map((label, i) => {
            const bit = 1 << i, active = !!(mask & bit);
            return button((active ? "\u2713 " : "") + label, () => setMask(mask ^ bit), {
                key: label, active, title: "Include " + label.toLowerCase(), disabled: mask === bit,
                style: { width: i === 1 ? "120px" : "88px", ...(active ? {
                    color: "#ffffff", backgroundColor: "#176d8e", border: "1px solid #69d5f7"
                } : {}) }
            });
        })),
        h("div", { style: { ...spread, marginTop: "8px" } },
            button("Copy", () => api.trigger(group, "copyStyle", selection),
                { style: { width: "150px" }, title: "Copy this torch's settings" }),
            button("Paste", () => api.trigger(group, "pasteStyle", mask, selection), {
                style: { width: "150px" }, disabled: copied < 0, title: "Paste only the checked settings" })),
        copied >= 0 && h("div", { style: { ...spread, marginTop: "6px" } },
            h("div", { style: { color: "#adc3d2", fontSize: "14px" } }, "Clipboard"), summary(copied, mask)),
        h("div", { style: { ...row, marginTop: "14px" } },
            modelTab("This model", scope === 1, () => setScope(1), "Only this model and mounting type"),
            modelTab("All torches", scope === 0, () => setScope(0), "All 14 Torches models")),
        h("div", { style: { ...spread, marginTop: "9px" } },
            button("Select area", () => action("beginArea"), {
                style: { width: scope === 1 ? "150px" : "312px" }, title: "Draw an area or brush over torches" }),
            scope === 1 && button("Citywide", () => action("beginArea", 2), {
                style: { width: "150px" }, title: "Review all torches of this model in the city" })),
        button(preset < 0 ? "Use for new torches" : "Update preset", () => action("startPlacement"), {
            style: { width: "312px", marginTop: "8px" }, title: "Use the checked settings on newly placed torches" }));
}

// The simulation sends one immutable list of projected torch heads per view.
// Normalized points keep the hit test independent of the game's UI scale.
const radii = [20, 40, 80, 160, 240, 320, 480];
function distanceSquared(p, a, b) {
    const dx = b[0] - a[0], dy = b[1] - a[1];
    const x = p[0] - a[0], y = p[1] - a[1];
    const length = dx * dx + dy * dy;
    const t = length ? Math.max(0, Math.min(1, (x * dx + y * dy) / length)) : 0;
    return (x - t * dx) ** 2 + (y - t * dy) ** 2;
}

function inside(p, nodes) {
    let hit = false;
    for (let i = 0, j = nodes.length - 1; i < nodes.length; j = i++) {
        const a = nodes[j], b = nodes[i];
        if (distanceSquared(p, a, b) < 0.01) return true;
        if ((a[1] > p[1]) !== (b[1] > p[1]) &&
            p[0] < a[0] + (p[1] - a[1]) * (b[0] - a[0]) / (b[1] - a[1])) hit = !hit;
    }
    return hit;
}

function edge(a, b, key, ghost = false) {
    const dx = b[0] - a[0], dy = b[1] - a[1], length = Math.sqrt(dx * dx + dy * dy);
    return h("div", { key, style: {
        position: "absolute", left: (a[0] + b[0] - length) / 2 + "px", top: (a[1] + b[1]) / 2 - 1 + "px",
        width: length + "px", height: "3px", backgroundColor: ghost ? "#76b4c9" : "#62e4ff",
        transform: "rotate(" + Math.atan2(dy, dx) * 180 / Math.PI + "deg)", pointerEvents: "none"
    }});
}

function circle(p, size, color, fill, key) {
    return h("div", { key, style: {
        position: "absolute", left: p[0] - size / 2 + "px", top: p[1] - size / 2 + "px",
        width: size + "px", height: size + "px", borderRadius: size / 2 + "px",
        border: "2px solid " + color, backgroundColor: fill, pointerEvents: "none"
    }});
}

function AreaOverlay({ ticket, points, styleValue, model, total }) {
    const city = total >= 0;
    const [paint, setPaint] = React.useState(false);
    const [size, setSize] = React.useState(2);
    const [cursor, setCursor] = React.useState(null);
    const [nodes, setNodes] = React.useState([]);
    const [closed, setClosed] = React.useState(false);
    const [picked, setPicked] = React.useState("");
    const stroke = React.useRef(null);
    const dots = React.useMemo(() => points ? points.split(" ").map(xy => xy.split(",").map(Number)) : [], [points]);
    const amount = city ? total : picked.split("1").length - 1;
    const exit = () => api.trigger(group, "cancelArea", ticket);
    React.useEffect(() => {
        function key(e) {
            if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); exit(); }
        }
        window.addEventListener("keydown", key, true);
        window.addEventListener("blur", exit);
        return () => {
            window.removeEventListener("keydown", key, true);
            window.removeEventListener("blur", exit);
        };
    }, [ticket]);

    function resetPath() {
        stroke.current = null;
        setNodes([]);
        setClosed(false);
        setCursor(null);
    }
    function choose(brush) {
        if (brush === paint) return;
        resetPath();
        setPaint(brush);
    }
    function position(e) {
        const rect = e.currentTarget.getBoundingClientRect();
        if (!(rect.width > 0 && rect.height > 0)) return null;
        return { p: [e.clientX - rect.left, e.clientY - rect.top], w: rect.width, h: rect.height };
    }
    function select(view, hit, remove) {
        const x = view.w / 9999, y = view.h / 9999;
        setPicked(old => dots.map(([u, v], i) => hit([u * x, v * y])
            ? (remove ? "0" : "1") : old[i] || "0").join(""));
    }
    function sweep(view) {
        const { from, remove } = stroke.current;
        // Test the segment, not just individual events. Fast strokes have no gaps.
        select(view, p => distanceSquared(p, from, view.p) <= radii[size] ** 2, remove);
        stroke.current.from = view.p;
    }
    function nearStart(p) {
        return nodes.length >= 3 && distanceSquared(p, nodes[0], nodes[0]) <= 18 ** 2;
    }
    function start(e) {
        e.stopPropagation();
        e.preventDefault();
        if (city || (e.button !== 0 && e.button !== 2)) return;
        const view = position(e);
        if (!view) return;
        setCursor(view.p);
        if (paint) {
            stroke.current = { from: view.p, remove: e.button === 2 };
            sweep(view);
        } else if (e.button === 2) {
            if (!closed) setNodes(nodes.slice(0, -1));
        } else if (closed) {
            setNodes([view.p]);
            setClosed(false);
        } else if (nearStart(view.p)) {
            select(view, p => inside(p, nodes), false);
            setClosed(true);
        } else if (!nodes.length || distanceSquared(view.p, nodes[nodes.length - 1], nodes[nodes.length - 1]) > 9) {
            setNodes([...nodes, view.p]);
        }
    }
    function move(e) {
        if (city) return;
        const view = position(e);
        if (!view) return;
        setCursor(view.p);
        if (stroke.current) sweep(view);
    }
    function leave() { stroke.current = null; setCursor(null); }
    const marks = React.useMemo(() => dots.map(([x, y], i) => picked[i] === "1" &&
        h("div", { key: "t" + i, style: {
            position: "absolute", left: x * 100 / 9999 + "%", top: y * 100 / 9999 + "%",
            width: "20px", height: "20px", transform: "translate(-50%, -50%)",
            border: "2px solid #8ceaff", borderRadius: "10px", boxShadow: "0 0 3px #0a2439", pointerEvents: "none"
        }})), [dots, picked]);
    const closing = !closed && cursor && nearStart(cursor);
    const canApply = amount > 0 && (closed || !nodes.length);
    const tip = paint ? "Left to add, right to remove" : nodes.length && !closed
        ? "Click first point to close. Right-click to undo." : "Click to place corners";
    return h("div", { style: {
        position: "absolute", left: "0px", top: "0px", width: "100vw", height: "100vh",
        zIndex: 250, pointerEvents: "auto", cursor: city ? "default" : "crosshair",
        backgroundColor: city ? "rgba(5,13,22,0.48)" : "rgba(5,13,22,0.12)"
    }, onMouseDown: start, onMouseMove: move, onMouseLeave: leave,
        onMouseUp: e => { if (stroke.current) move(e); stroke.current = null; },
        onContextMenu: e => e.preventDefault(), onClick: e => e.stopPropagation() },
        ...nodes.map((p, i) => i > 0 && edge(nodes[i - 1], p, "line" + i)),
        closed && edge(nodes[nodes.length - 1], nodes[0], "close"),
        !closed && nodes.length > 0 && cursor && edge(nodes[nodes.length - 1], closing ? nodes[0] : cursor, "live", !closing),
        ...nodes.map((p, i) => circle(p, i ? 14 : closing ? 29 : 21, "#e1fbff", i ? "#137da4" : "#25b7de", "node" + i)),
        paint && cursor && circle(cursor, radii[size] * 2, stroke.current && stroke.current.remove ? "#ff9696" : "#66e9ff",
            stroke.current && stroke.current.remove ? "rgba(225,50,45,0.14)" : "rgba(50,173,225,0.13)", "brush"),
        marks,
        h("div", { style: { ...surface, ...row, top: city ? "42%" : "5%", padding: "10px 12px", cursor: "default" },
            onMouseDown: e => e.stopPropagation(), onMouseMove: e => e.stopPropagation(), onMouseEnter: leave },
            h("div", { style: { marginRight: "18px" } },
                h("div", { style: { fontWeight: "bold", marginBottom: "4px" } },
                    city ? "Apply to " + amount + " in this city?" : amount + (amount === 1 ? " torch selected" : " torches selected")),
                h("div", { style: { color: "#b9dbe9", fontSize: "14px", marginBottom: "3px" } }, model),
                summary(styleValue)),
            !city && h("div", { style: { marginRight: "18px", minWidth: "224px" } },
                h("div", { style: row },
                    button("Area", () => choose(false), { active: !paint, style: { width: "77px", marginRight: "5px" } }),
                    button("Brush", () => choose(true), { active: paint, style: { width: "77px", marginRight: "5px" } }),
                    paint && button("-", () => setSize(size - 1), { title: "Smaller brush", disabled: !size, style: { width: "32px" } }),
                    paint && button("+", () => setSize(size + 1), { title: "Larger brush", disabled: size === radii.length - 1,
                        style: { width: "32px", marginLeft: "4px" } })),
                h("div", { style: { marginTop: "5px", fontSize: "14px", color: "#b9dbe9" } }, tip)),
            !city && button("Clear", () => { resetPath(); setPicked(""); }, {
                disabled: !nodes.length && !amount, style: { marginRight: "7px" } }),
            button("Cancel", exit, { style: { marginRight: "7px" } }),
            button("Apply", () => api.trigger(group, "applyArea", city ? "" : picked, ticket), {
                disabled: !canApply, active: canApply, style: { minWidth: "80px" } })));
}


function TorchModePanel() {
    const current = api.useValue(mode);
    const setting = api.useValue(color);
    const level = api.useValue(brightness);
    const selection = api.useValue(token);
    const copied = api.useValue(clipboard);
    const preset = api.useValue(placement);
    const ticket = api.useValue(areaTicket);
    const points = api.useValue(areaPoints);
    const styleValue = api.useValue(areaStyle);
    const feedback = api.useValue(batchMessage);
    const [expanded, setExpanded] = React.useState(false);
    const [mask, setMask] = React.useState(7);
    const [scope, setScope] = React.useState(1);
    const model = api.useValue(areaModel);
    const presetModel = api.useValue(placementModel);
    const total = api.useValue(cityCount);
    if (ticket !== 0) return h(AreaOverlay, { key: ticket, ticket, points, styleValue, model, total });
    if (current < 0 || current >= names.length) {
        if (preset < 0 && !feedback) return null;
        return h("div", { style: { ...surface, top: "5%", minWidth: "245px", paddingTop: "3px" } },
            preset >= 0 && placementBar(preset, presetModel),
            feedback && h("div", { style: { marginTop: "9px" } }, feedback));
    }
    return h("div", { style: expanded ? { ...surface, left: "20px", top: "20%", transform: "none" } : surface },
    h("div", { style: { ...spread, marginBottom: "7px" } },
        h("div", { style: { fontWeight: "bold" } }, "Torch lighting"),
        h("button", {
            type: "button", "aria-expanded": expanded, "aria-label": "Extra",
            title: expanded ? "Hide multiple torch settings" : "Show multiple torch settings",
            onMouseDown: e => e.stopPropagation(),
            onClick: e => { e.stopPropagation(); setExpanded(!expanded); },
            style: { ...row, justifyContent: "center", width: "83px", height: "30px", padding: "0px",
                fontSize: "15px", color: "#eaf3f8",
                backgroundColor: expanded ? "#176d8e" : "#344451", borderRadius: "4px",
                border: "1px solid " + (expanded ? "#69d5f7" : "#698292") }
        }, "Extra", h("div", { style: {
            width: "9px", height: "9px", marginLeft: "10px", marginTop: expanded ? "4px" : "-4px",
            borderRight: "2px solid #eaf3f8", borderBottom: "2px solid #eaf3f8",
            transform: expanded ? "rotate(225deg)" : "rotate(45deg)", pointerEvents: "none"
        }}))),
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
    React.createElement(LightControls, { key: selection, selection, value: setting, level }),
    expanded && h(BatchControls, { selection, mask, setMask, copied, preset, scope, setScope }),
    preset >= 0 && placementBar(preset, presetModel),
    feedback && h("div", { style: { fontSize: "14px", marginTop: "8px", color: "#91eaff" } }, feedback));
}

function register(registry) {
    registry.append("Game", TorchModePanel);
    console.log("FraggnAUT Torches: mode panel registered");
}
export const hasCSS = false;
export default register;
