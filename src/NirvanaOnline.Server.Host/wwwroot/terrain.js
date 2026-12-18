"use strict";
window.NirvanaTerrain = (() => {
  const slots = [[".","grass"],["s","path"],["#","rock"],["~","water"]];
  function rgb565(v) {
    return [Math.round((v >> 11) * 255 / 31), Math.round(((v >> 5) & 63) * 255 / 63),
      Math.round((v & 31) * 255 / 31),255];
  }
  const mix = (a,b,wa,wb,n) => a.map((v,i)=>Math.floor((v*wa+b[i]*wb)/n));
  function alphaPalette(a,b) {
    if(a>b)return [a,b,...Array.from({length:6},(_,i)=>Math.floor(((6-i)*a+(i+1)*b)/7))];
    return [a,b,...Array.from({length:4},(_,i)=>Math.floor(((4-i)*a+(i+1)*b)/5)),0,255];
  }
  function decodeDds(buffer) {
    if(buffer.byteLength<128)throw Error("Cabecera DDS incompleta.");
    const d=new DataView(buffer), u=(i)=>d.getUint32(i,true);
    if(u(0)!==0x20534444 || u(4)!==124 || u(76)!==32 || (u(112)&0x200200))
      throw Error("Se requiere una textura DDS 2D.");
    const w=u(16),h=u(12);
    if(!w||!h||w>2048||h>2048)throw Error("La textura DDS debe tener hasta 2048 × 2048.");
    const format=String.fromCharCode(...new Uint8Array(buffer,84,4)), flags=u(80), size=format==="DXT1"?8:16;
    const pixels=new Uint8ClampedArray(w*h*4);
    if ((flags&4) && ["DXT1","DXT3","DXT5"].includes(format)) {
      const cols=Math.ceil(w/4),rows=Math.ceil(h/4);
      if(128+cols*rows*size>buffer.byteLength)throw Error("Bloques DDS incompletos.");
      for(let by=0,o=128;by<rows;by++)for(let bx=0;bx<cols;bx++,o+=size){
        const c=o+(size===8?0:8), v0=d.getUint16(c,true),v1=d.getUint16(c+2,true);
        const a=rgb565(v0),b=rgb565(v1);
        const palette=(size===8&&v0<=v1)?[a,b,mix(a,b,1,1,2),[0,0,0,0]]:
          [a,b,mix(a,b,2,1,3),mix(a,b,1,2,3)];
        const indexes=u(c+4), ap=format==="DXT5"?alphaPalette(d.getUint8(o),d.getUint8(o+1)):null;
        const a5lo=ap?u(o+2):0,a5hi=ap?d.getUint16(o+6,true):0;
        for(let y=0;y<4;y++)for(let x=0;x<4;x++){
          const px=bx*4+x,py=by*4+y,i=y*4+x;if(px>=w||py>=h)continue;
          const rgba=palette[(indexes>>>(i*2))&3], j=(py*w+px)*4;
          pixels.set(rgba,j);
          if(format==="DXT3")pixels[j+3]=((d.getUint8(o+(i>>1))>>((i&1)*4))&15)*17;
          else if(ap){
            const shift=i*3;
            const code=shift<32?((a5lo>>>shift)|(shift===30?(a5hi<<2):0))&7:(a5hi>>>(shift-32))&7;
            pixels[j+3]=ap[code];
          }
        }
      }
    } else if (!(flags&4) && (flags&0x40) && [24,32].includes(u(88))) {
      const bytes=u(88)/8, masks=[u(92),u(96),u(100),u(104)];
      const shifts=masks.map(mask=>[0,8,16,24].find(i=>((0xff<<i)>>>0)===mask));
      if(shifts.slice(0,3).some(n=>n===undefined||n/8>=bytes)||
          (masks[3]&&(shifts[3]===undefined||shifts[3]/8>=bytes))||
          new Set(shifts.filter(n=>n!==undefined)).size!==(masks[3]?4:3))
        throw Error("Canales RGB de DDS no admitidos.");
      const stride=(u(8)&8)?u(20):w*bytes;
      if(stride<w*bytes||128+stride*h>buffer.byteLength)throw Error("Filas DDS incompletas.");
      for(let y=0;y<h;y++)for(let x=0;x<w;x++){
        const o=128+y*stride+x*bytes,j=(y*w+x)*4;
        for(let k=0;k<4;k++)pixels[j+k]=k===3&&!masks[3]?255:d.getUint8(o+(shifts[k]/8));
      }
    }else throw Error("DDS no admitido. Usa DXT1, DXT3, DXT5, RGB de 24/32 bits o exporta a PNG.");
    return new ImageData(pixels,w,h);
  }
  async function load(){
    const result=await Promise.all(slots.map(async ([tile,name])=>{
      try{
        const response=await fetch("/api/terrain/"+name,{cache:"no-store",signal:AbortSignal.timeout(7000)});
        if(response.status===204)return {tile};
        if(!response.ok)throw Error("No se pudo leer la textura.");
        const type=response.headers.get("Content-Type");
        const image=type==="application/octet-stream"?await createImageBitmap(decodeDds(await response.arrayBuffer())):
          await createImageBitmap(await response.blob());
        if(image.width>2048||image.height>2048){image.close();throw Error("Textura demasiado grande.");}
        return {tile,image};
      }catch{return {tile,error:name};}
    }));
    return {images:new Map(result.filter(r=>r.image).map(r=>[r.tile,r.image])),
      errors:result.flatMap(r=>r.error?[r.error]:[])};
  }
  async function loadJina(){
    let tiles=[];
    try{
      const manifest=await fetch("/api/terrain/jina",{cache:"no-store",signal:AbortSignal.timeout(7000)});
      if(!manifest.ok)throw Error("No se pudo consultar el paquete de Jina1st.");
      const info=await manifest.json();
      if(!info.available)return {error:info.error};
      const jobs=Array.from({length:16},async (_,i)=>{
        const response=await fetch("/api/terrain/jina/"+i,{cache:"no-store",signal:AbortSignal.timeout(12000)});
        if(!response.ok)throw Error("Falta una sección de Jina1st.");
        return createImageBitmap(decodeDds(await response.arrayBuffer()));
      });
      const results=await Promise.allSettled(jobs);
      tiles=results.flatMap(r=>r.status==="fulfilled"?[r.value]:[]);
      if(tiles.length!==16)throw Error("No se pudo cargar completo el terreno de Jina1st.");
      const atlas=document.createElement("canvas");atlas.width=atlas.height=2048;
      const ctx=atlas.getContext("2d");
      for(const [i,tile] of tiles.entries())ctx.drawImage(tile,(i%4)*512,Math.floor(i/4)*512);
      return {atlas};
    }catch(err){return {error:err.message||"No se pudo abrir el terreno de Jina1st."};}
    finally{for(const tile of tiles)tile.close();}
  }
  return {decodeDds,load,loadJina};
})();
