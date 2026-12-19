"use strict";

// Original pixel art: small reusable tile and sprite primitives, no image downloads.
const NirvanaPixel = (() => {
  const px = (g, col, x, y, w = 1, h = 1) => {
    g.fillStyle = col;
    g.fillRect(x, y, w, h);
  };
  const skins = [
    ["#f8d9ac","#ce956c"], ["#e9b281","#ad7152"], ["#c38b5e","#905237"],
    ["#a86849","#714133"], ["#80503d","#543124"], ["#5d3b32","#39251f"]
  ];
  const colors = {
    barbaro:["#e08a59","#8e4a36"], tanque:["#9eb5c0","#495a78"],
    asesino:["#bb94dd","#584568"], arquero:["#bccb72","#57733d"],
    peleador:["#f1c077","#905f44"], curador:["#7edbc1","#3e8077"],
    hechicero:["#80b4eb","#525da1"], invocador:["#e592bb","#7c476f"]
  };
  function floor(g, kind, x, y, neighbors) {
    const seed = (x * 73 + y * 139 + x * y * 19) >>> 0;
    const rng = n => ((Math.imul(seed+1, 1597334677) >>> n) ^ (seed >> n)) >>> 0;
    g.save();g.translate(x*16,y*16);
    const grass = ["#294b3b","#2b4e3b","#2d503e","#2c4d3f"][seed%4];
    px(g,grass,0,0,16,16);
    if(kind==="~"){
      px(g,"#1e3940",0,0,16,16);
      px(g,["#23535a","#25565e","#24545b"][seed%3],0,0,16,16);
      for(let i=0;i<3;i++){
        const a=rng(i+3)%12, b=rng(i+10)%14;
        px(g,i===1?"#377176":"#2c6268",a,b,3+i,1);
      }
      for(const [dir,a,b,w,h] of [["n",0,0,16,2],["s",0,14,16,2],["w",0,0,2,16],["e",14,0,2,16]]){
        if(neighbors[dir]!=="~"){px(g,"#587160",a,b,w,h);px(g,"#518284",a+(dir==="w"?2:dir==="e"?-1:0),b+(dir==="n"?2:dir==="s"?-1:0),dir==="w"||dir==="e"?1:w,dir==="n"||dir==="s"?1:h);}
      }
    }else if(kind==="#"){
      px(g,"#203931",1,8,15,8);px(g,"#39453e",2,4,13,10);
      px(g,"#505952",3,3,11,8);px(g,"#677063",4,2,7,3);
      px(g,"#424d43",6,8,8,5);px(g,"#547551",3,11,4,3);
      if(seed%2)px(g,"#7d866c",5,3,4);
    }else if(kind==="s"){
      px(g,"#646047",0,0,16,16);px(g,seed%2?"#7a6a4e":"#76674b",1,1,14,14);
      for(let i=0;i<5;i++){
        px(g,i%2?"#9b8560":"#605b43",2+rng(i+2)%12,2+rng(i+12)%12,i%2?2:1,1);
      }
      for(const [dir,a,b,w,h] of [["n",0,0,16,2],["s",0,14,16,2],["w",0,0,2,16],["e",14,0,2,16]]){
        if(neighbors[dir]!== "s")px(g,grass,a,b,w,h);
      }
    }else{
      for(let i=0;i<7;i++){
        const a=1+rng(i+2)%13,b=2+rng(i+12)%12;
        px(g,i%2?"#3a6045":"#244333",a,b,1,i%3+1);
      }
      if(seed%9===0){
        px(g,"#739357",5,8,1,4);px(g,"#b8b365",4,8,3);px(g,"#d3b579",5,7);
        px(g,"#77945d",10,4,1,3);
      }else if(seed%13===0){
        px(g,"#1d3b32",6,7,7,7);px(g,"#385c43",6,5,6,7);px(g,"#557955",8,4,3,3);
      }
    }
    g.restore();
  }
  function person(g, actor = {}, frame = 0, moving = false) {
    const {height=1,hair=0,skin=2}=actor.appearance ?? {};
    const [light,dark]=skins[skin]??skins[2];
    const [cloth,shade]=colors[actor.vocation]??colors.peleador;
    const ink="#1c252c", boot="#3c3036", h=height-1, leg=moving?frame%2:0;
    const hairColor=["#392b2d","#694438","#bc8250","#292633","#b54e4d"][hair];
    px(g,"#182a29",3,14,10,2);
    if(actor.ward>0){px(g,"#62adce",1,6,2,6);px(g,"#83ccda",2,5,3);px(g,"#83ccda",2,12,3);}
    px(g,ink,4,7-h,8,7+h);px(g,shade,5,9-h,6,4+h);
    px(g,cloth,5,8-h,6,3);px(g,"#eee0a8",7,10-h,2);
    px(g,boot,5,13-leg,2,2);px(g,boot,9,12+leg,2,2);
    px(g,ink,5,1-h,6,6);px(g,hairColor,5,1-h,6,3);
    if(hair===1){px(g,hairColor,4,2-h,2,7);px(g,hairColor,10,2-h,2,7);}
    if(hair===2){px(g,hairColor,10,2-h,3,4);px(g,"#e9ae63",5,1-h,5);}
    if(hair===3){px(g,hairColor,4,1-h,8,3);px(g,"#534560",6,1-h,4);}
    if(hair===4){px(g,hairColor,6,0-h,4,2);px(g,hairColor,11,3-h,2,4);}
    px(g,dark,5,4-h,6,3);px(g,light,6,4-h,4,2);px(g,ink,actor.facing===-1?6:9,4-h);
    px(g,light,4,9-h,1,2);px(g,dark,11,9-h,1,2);
    if(actor.shield){
      px(g,"#483f3e",2,8-h,4,5);px(g,"#9eaaad",2,8-h,4,3);px(g,"#e6d4a0",3,9-h,2);
    }
    const arm=actor.weapon ?? "espada";
    if(arm==="guantes"){px(g,"#ca6a58",11,9-h,3,2);if(!actor.shield)px(g,"#ca6a58",2,9-h,3,2);}
    else if(arm==="arco"){px(g,"#bd9164",13,6-h,1,6);px(g,"#bd9164",12,5-h);px(g,"#bd9164",12,12-h);px(g,"#e7d8b1",12,6-h,1,6);}
    else if(arm==="baston"){px(g,"#ad7a56",13,5-h,1,8);px(g,"#aecaf5",12,3-h,3,2);px(g,"#e4ebff",13,2-h);}
    else{px(g,"#e1e4c9",13,4-h,1,5);px(g,"#ba8d54",12,9-h,3);px(g,"#9a684b",13,10-h,1,2);}
    if(actor.familiar>0) familiar(g,frame);
  }
  function familiar(g,frame){
    const y=2+(frame%3===1?1:0);
    px(g,"#624a81",0,y,4,4);px(g,"#ba92ed",0,y+1,4,2);px(g,"#ede2ff",1,y+1,2,2);
  }
  function creature(g,type,frame){
    const step=frame%4===0?1:0;
    px(g,"#1b2f2d",1,13,14,3);
    if(type==="sentinel"){
      px(g,"#403d43",2,6-step,12,8);px(g,"#d4c4ae",3,4-step,10,7);
      px(g,"#ebd6b8",4,3-step,7,3);px(g,"#a19381",3,9-step,10,4);
      px(g,"#7e7066",2,6-step,2,6);px(g,"#7e7066",12,6-step,2,6);
      px(g,"#543a42",6,6-step,5,2);px(g,"#f09a70",7,6-step,3);
      px(g,"#a19381",4,12,2,2);px(g,"#a19381",10,12,2,2);
    }else{
      px(g,"#382d2c",2,7-step,12,7);px(g,"#917346",3,7-step,10,5);
      px(g,"#d4a95b",4,6-step,8,3);px(g,"#3e6546",5,4-step,6,2);px(g,"#83a851",8,2-step,4,2);
      px(g,"#261e27",5,8-step,2,2);px(g,"#261e27",10,8-step,2,2);
      px(g,"#b7834d",3,12,3,2);px(g,"#b7834d",10,12,3,2);
    }
  }
  return {floor,person,creature};
})();
