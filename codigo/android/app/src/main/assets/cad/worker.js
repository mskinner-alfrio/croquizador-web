importScripts('vendor/replicad.js','solid-engine.js');
// El motor OCCT se inicializa UNA vez por worker y se reutiliza entre piezas.
// El primer mensaje ({init,wasm}) puede traer el módulo WASM ya compilado por host.html.
let enginePromise=null;
function start(compiled){
 if(enginePromise)return enginePromise;
 enginePromise=(async()=>{
  const module=await import('./vendor/occt.js');
  const options={locateFile:name=>new URL('vendor/occt.wasm',self.location.href).href,print:()=>{},printErr:()=>{}};
  if(compiled)options.instantiateWasm=(imports,done)=>{WebAssembly.instantiate(compiled,imports).then(instance=>done(instance,compiled));return {};};
  const oc=await module.default(options);
  replicad.setOC(oc);return CroquizadorCAD.create(replicad,oc);
 })();
 return enginePromise;
}
self.onmessage=async function(event){
 const data=event.data;
 if(data.init){start(data.wasm).then(()=>self.postMessage({warm:true}),()=>{});return;}
 try{
  const engine=await start(null);
  const result=engine.run(data.document,data.mode||'all',message=>self.postMessage({key:data.key,progress:message}));
  self.postMessage({key:data.key,result});
 }catch(e){self.postMessage({key:data.key,error:typeof e==='string'?e:e.message||'Falló el motor geométrico'});}
};
