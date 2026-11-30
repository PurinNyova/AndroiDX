// Extracted from KanadeDX-Oniimai tests/native_state_test.cpp (GPL-3.0-only),
// commit 888e370fd990bdf1a1fc5ed7895bcec98bcd293b: only the InputState cases, unmodified.
#include "../input_state.h"
#include <stdio.h>
#define CHECK(x) do { ++checks; if(!(x)) { printf("FAIL line %d: %s\n", __LINE__, #x); return 1; } } while(0)
int main(){
    int checks=0;InputState s;
    s.submit(1,1,0,false,100);s.frame(100);
    CHECK(s.takeTouch(0,100)==0);CHECK(!s.button(2,false,100));
    s.submit(1,1,0,true,110);s.frame(110);
    CHECK(s.takeTouch(0,110)==1);CHECK(s.button(2,false,110));CHECK(s.button(2,true,110));
    CHECK(s.button(2,true,110)); // repeated queries in a frame see the same edge
    s.submit(1,1,0,true,120);s.frame(120);
    CHECK(s.button(2,false,120));CHECK(!s.button(2,true,120));CHECK(s.takeTouch(0,120)==1);
    s.submit(0,0,0,true,130);s.frame(130);CHECK(!s.button(2,false,130));CHECK(s.takeTouch(0,130)==0);
    s.submit(0,1,0,true,131);s.frame(131);CHECK(s.button(2,true,131));
    // A short complete pulse between game frames survives for exactly one frame.
    s.submit(0,0,0,true,140);s.frame(140);
    s.submit(1ull<<33,128,0,true,141);s.submit(0,0,0,true,142);s.frame(150);
    CHECK(s.button(9,false,150));CHECK(s.button(9,true,150));CHECK(s.takeTouch(0,150)==(1ull<<33));
    s.frame(160);CHECK(!s.button(9,false,160));CHECK(s.takeTouch(0,160)==0);
    s.submit((1ull<<34)-1,255,0,true,170);s.frame(170);
    CHECK(s.takeTouch(0,170)==((1ull<<34)-1));
    for(int i=2;i<=9;i++)CHECK(s.button(i,false,170));
    int otherIds[]={0,1,10,11,18,19,-1,20};
    for(int id:otherIds)CHECK(!s.button(id,false,170));
    s.submit(5,129,1,true,180);s.frame(180);
    CHECK(s.takeTouch(0,180)==0);CHECK(s.takeTouch(1,180)==5);
    CHECK(s.button(11,false,180));CHECK(s.button(18,false,180));CHECK(!s.button(2,false,180));
    s.submit(5,129,1,false,181);CHECK(!s.button(11,false,181));CHECK(s.takeTouch(1,181)==0);
    s.submit(~uint64_t{0},~uint32_t{0},0,true,200);s.frame(200);
    CHECK(s.takeTouch(0,200)==((1ull<<34)-1));
    s.frame(701);CHECK(!s.active);CHECK(!s.button(2,false,701));CHECK(s.takeTouch(0,701)==0);
    s.submit(1,1,0,true,800);s.frame(800);s.frame(1);CHECK(!s.active);
    s.submit(0,0,0,true,900);s.frame(900);CHECK(s.rising==0);
    CHECK(s.touchUpdate(0,false));CHECK(!s.touchUpdate(1,false));
    s.submit(0,0,0,false,910);
    CHECK(s.touchUpdate(0,false));CHECK(s.touchUpdate(0,false));CHECK(s.touchUpdate(0,false));
    CHECK(!s.touchUpdate(0,false));CHECK(s.touchUpdate(0,true));
    s.submit(1,0,0,true,920);CHECK(s.touchUpdate(0,false));
    s.submit(1,0,1,true,930);CHECK(s.touchUpdate(0,false));CHECK(s.touchUpdate(1,false));
    CHECK(s.takeTouch(1,1500)==0);CHECK(s.touchUpdate(1,false));CHECK(s.touchUpdate(1,false));CHECK(s.touchUpdate(1,false));CHECK(!s.touchUpdate(1,false));
    // The ninth bit is Kanade's Select button, isolated for each player.
    s.submit(0,256,0,true,1600);s.frame(1600);
    CHECK(s.button(10,false,1600));CHECK(s.button(10,true,1600));CHECK(!s.button(19,false,1600));
    s.frame(1601);CHECK(s.button(10,false,1601));CHECK(!s.button(10,true,1601));
    s.submit(0,0,0,true,1602);s.frame(1602);CHECK(!s.button(10,false,1602));
    s.submit(0,256,1,true,1603);s.frame(1603);CHECK(s.button(19,true,1603));CHECK(!s.button(10,false,1603));
    s.submit(0,512,1,true,1604);s.frame(1604);CHECK(!s.button(20,false,1604));CHECK(!s.button(19,false,1604));
    s.submit(0,256,1,true,1605);s.submit(0,0,1,true,1606);s.frame(1607);CHECK(s.button(19,true,1607));
    s.frame(1608);CHECK(!s.button(19,false,1608));
    // Cabinet TEST/SERVICE enter the existing game system-input pipeline.
    for(int p=0;p<2;p++){
        InputState cabinet;
        for(int system=0;system<2;system++){
            uint32_t mask=system==0?512:1024;
            cabinet.submit(0,mask,p,true,100);cabinet.frame(100);
            CHECK(cabinet.button(system,false,100));CHECK(cabinet.button(system,true,100));
            CHECK(!cabinet.button(1-system,false,100));
            for(int id=2;id<=20;id++)CHECK(!cabinet.button(id,false,100));
            CHECK(!cabinet.button(-1,false,100));
            cabinet.submit(0,mask,p,true,110);cabinet.frame(110);
            CHECK(cabinet.button(system,false,110));CHECK(!cabinet.button(system,true,110));
            cabinet.submit(0,0,p,true,111);cabinet.frame(120);
            CHECK(!cabinet.button(system,false,120));CHECK(!cabinet.button(system,true,120));
            cabinet.submit(0,mask,p,true,121);cabinet.submit(0,0,p,true,122);cabinet.frame(130);
            CHECK(cabinet.button(system,true,130));CHECK(cabinet.button(system,false,130));
            cabinet.frame(140);CHECK(!cabinet.button(system,false,140));
        }
        cabinet.submit(1,1793,p,true,200);cabinet.frame(200);
        CHECK(cabinet.button(0,true,200)&&cabinet.button(1,true,200));
        CHECK(cabinet.button(p==0?2:11,true,200));CHECK(cabinet.button(p==0?10:19,true,200));
        cabinet.submit(0,1536,p,false,201);cabinet.frame(201);
        CHECK(!cabinet.button(0,false,201)&&!cabinet.button(1,true,201));
        cabinet.submit(0,1536,p,true,300);cabinet.frame(300);
        CHECK(!cabinet.button(0,false,801)&&!cabinet.button(1,true,801)); // Stale USB release.
        cabinet.submit(0,1536,p,true,900);cabinet.frame(900);cabinet.reset();
        CHECK(!cabinet.button(0,false,900)&&!cabinet.button(1,true,900));
        cabinet.submit(0,1u<<11,p,true,1000);cabinet.frame(1000);
        CHECK(cabinet.frameButtons==0); // No unspecified transport bits.
    }
    printf("input_state: %d checks passed\n", checks);
    return 0;
}
