import assert from "node:assert/strict";
let state = {mode:-1,selectionToken:41}, panel, call;
globalThis.window = {
   React: {createElement: (type, props, ...children)=>({type,props,children})},
   "cs2/api": {bindValue:(group,key,def)=>{assert.equal(group,"FraggnAUT.Torches");assert.equal(state[key]===undefined,false);return key;}, useValue:key=>state[key], trigger:(...args)=>{call=args;}}
};
const {default:register} = await import('../FraggnAUT.Torches.mjs');
register({append:(where,component)=>{ assert.equal(where,"Game"); panel=component; }});
for(const m of [-1,3,200]) {state.mode=m; assert.equal(panel(),null);}
for(const m of [0,1,2]){
    state.mode=m;
    const buttons=panel().children[1].children;
    assert.equal(buttons.length,3);
    buttons.forEach(({props},i)=>{
        assert.equal(props.disabled, i===m);
        if(m!==i) {
           let stopped=false;
           props.onClick({stopPropagation:()=>stopped=true});
           assert.equal(stopped,true);
           assert.deepEqual(call,["FraggnAUT.Torches","setMode",i,41]);
        }
    })
}
console.log("PASS UI mock - hidden for invalid modes, correct disabled state, all 6 alternate clicks sent expected selection token and mode");
