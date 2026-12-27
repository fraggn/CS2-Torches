/*!
 * Cities: Skylines II UI Module
 * Id: FraggnAUT.Torches
 * Author: FraggnAUT
 * Version: 1.0.0
 * Dependencies:
 */
const group = "FraggnAUT.Torches";
const React = window.React;
const api = window["cs2/api"];
const mode = api.bindValue(group, "mode", -1);
const token = api.bindValue(group, "selectionToken", 0);
const names = ["Always On", "Always Off", "Automatic"];

function TorchModePanel() {
    const current = api.useValue(mode);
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
    ));
}

function register(registry) {
    registry.append("Game", TorchModePanel);
    console.log("FraggnAUT Torches: mode panel registered");
}
export const hasCSS = false;
export default register;
