using System;
using System.IO;
using System.Runtime.Serialization.Json;

static class SpatialLayoutCheck
{
    static void Check(bool yes) { if(!yes) throw new Exception("Workspace regression"); }

    static SpatialPanelLayout Panel(string id, int slot, float angle)
    {
        var p=new SpatialPanelLayout {spatialID=id,stream=slot,bundleID="app."+id,title="test"};
        p.Preset("standard",angle);
        return p;
    }

    static void CheckRayOverlap()
    {
        void CheckOrder(int[] slots,float left,float right,float center,int expected)
        {
            var hits=new SpatialPanelLayout.RayHits();
            foreach(int slot in slots)
            {
                float depth=slot==0 ? left : slot==1 ? right : center;
                // Unequal local scales must not change the order in world space.
                float scale=1<<slot;
                hits.Consider(slot,slot*.125f,-slot*.125f,-depth*scale,0,0,scale);
            }
            bool found=hits.Resolve(out int selected,out float u,out float v);
            Check(found==(expected>=0) && selected==expected);
            if(found) Check(u==.5f+expected*.125f && v==.5f+expected*.125f);
            else Check(u==0 && v==0);
        }

        foreach(var order in new[]{new[]{0,2,1},new[]{0,1,2},new[]{1,0,2},
                                   new[]{1,2,0},new[]{2,1,0},new[]{2,0,1}})
        {
            CheckOrder(order,2,3,2,-1);       // Front over the centre.
            CheckOrder(order,2,2,2,-1);
            CheckOrder(order,2,2.000009f,2.000018f,-1);
            CheckOrder(order,2,1,2,1);        // Tie behind the visible window.
            CheckOrder(order,2,3,1.99998f,2); // Distinct depth, preserve its UV.
        }
        var miss=new SpatialPanelLayout.RayHits();
        miss.Consider(1,1,0,-2,0,0,1);
        miss.Consider(2,0,0,2,0,0,-1);
        Check(!miss.Resolve(out int missSlot,out float x,out float y) && missSlot==-1 && x==0 && y==0);
        miss.Consider(0,.25f,0,-2,0,0,1);
        Check(miss.Resolve(out missSlot,out x,out y) && missSlot==0 && x==.75f && y==.5f);
        Console.WriteLine("PASS three-window overlap in all orders, unique front UV and miss");
    }

    static void CheckDeskGeometry()
    {
        SpatialPanelLayout Row(int slot) {
            var row=Panel("role"+slot,slot,0);
            row.title=""; row.bundleID="";
            return row;
        }
        var w=new SpatialLayout { name="Web",version=1,panels=new[]{Row(0),Row(2),Row(1)} };
        w.panels[2].shown=false;
        w.CheckDeskGeometry();
        foreach(var change in new Action<SpatialPanelLayout>[] {
            p=>p.bundleID="foreign",p=>p.title="unexpected",p=>p.windowID=5,p=>p.stream=3,
            p=>p.locked=true,p=>p.stream=1,p=>p.width=float.NaN })
        {
            w.panels[0]=Row(0);
            change(w.panels[0]);
            try { w.CheckDeskGeometry(); throw new Exception("unsafe live layout accepted"); }
            catch(FormatException) {}
        }
    }

    public static void Main()
    {
        CheckDeskGeometry();
        CheckRayOverlap();
        var saved=new SpatialLayout {version=1,name="test",panels=new[]{
            Panel("left",0,-30),Panel("center",2,0),Panel("right",1,30)}};
        var current=new[]{Panel("c",0,0),Panel("a",1,0),Panel("b",2,0)};
        current[0].bundleID="app.center";current[1].bundleID="app.right";current[2].bundleID="app.left";
        // Domain JSON round-trip; Unity's JsonUtility/file UI is exercised in the manual smoke test.
        using var bytes=new MemoryStream();
        var serializer=new DataContractJsonSerializer(typeof(SpatialLayout));
        saved.panels[1].groupMember=true;
        serializer.WriteObject(bytes,saved);
        bytes.Position=0;
        saved=(SpatialLayout)serializer.ReadObject(bytes);
        var isolated=Panel("immutable",1,25);
        var before=isolated.Copy();
        isolated.locked=true;
        Check(!isolated.Edit("move",12,0));
        isolated.Preset("wide",30);
        Check(isolated.azimuth==25);
        isolated.locked=false;
        Check(isolated.Edit("move",12,0) && isolated.azimuth==37);
        isolated.RestoreGeometry(before);
        Check(isolated.azimuth==25 && isolated.bundleID=="app.immutable");
        Check(saved.panels[1].groupMember && !saved.panels[0].groupMember);
        var edge=Panel("edge",4,178);
        float groupStep=edge.LimitGroupStep(saved.panels[1].LimitGroupStep(5));
        Check(groupStep==2);
        Check(saved.panels[1].LimitGroupStep(edge.LimitGroupStep(5))==groupStep);
        Check(Panel("left-edge",3,-179).LimitGroupStep(-5)==-1);
        var indices=saved.Resolve(current);
        Check(indices[0]==2 && indices[1]==0 && indices[2]==1);
        var item=saved.panels[2];
        item.Edit("move",45,-15); item.Edit("depth",1,0);item.Edit("rotate",8,4);
        item.Edit("size",0.5f,0);item.Edit("hide",0,0);
        Check(item.azimuth==75 && item.elevation==-15 && item.distance==3 && item.yaw==8 &&
              item.pitch==4 && Math.Abs(item.width-1.4f)<1e-5 && !item.shown);
        Check(!item.Edit("depth",float.NaN,0));
        item.Preset("focus",0);Check(item.shown && item.width>1 && item.distance==2);
        item.Preset("wide",30);Check(item.azimuth==45);
        for(int i=0;i<3;i++)
        {
            float v=i*0.5f;
            Check(SpatialPanelLayout.TryUV(v-0.5f,0.5f-v,out float u,out float t) && u==v && t==v);
        }
        Check(!SpatialPanelLayout.TryUV(1,0,out _,out _));
        Check(SpatialPanelLayout.Intersect(0,0,-4,.125f,.25f,2,3,out float dist,out float hitX,out float hitY)
              && dist==2 && hitX==.75f && hitY==0);
        foreach (float d in new [] {0f,-1f,float.NaN,float.PositiveInfinity})
            Check(!SpatialPanelLayout.Intersect(0,0,-1,0,0,d,3,out _,out _,out _));
        Check(!SpatialPanelLayout.Intersect(0,0,-4,0,0,2,1,out _,out _,out _));
        Check(!SpatialPanelLayout.Intersect(0,0,1,0,0,-1,3,out _,out _,out _));
        Check(!SpatialPanelLayout.Intersect(0,0,-1,1,0,1,3,out _,out _,out _));
        // Standard projection of the three 0.9 m panels onto the horizontal field of view.
        double angleHalf=Math.Atan(.45/2)*180/Math.PI;
        Check(2*angleHalf<30);
        Check(saved.panels[0].azimuth==-30 && saved.panels[1].azimuth==0);
        current[1].bundleID="app.center";
        bool rejected=false;try {saved.Resolve(current);} catch(FormatException){rejected=true;}
        Check(rejected);
        Console.WriteLine("PASS JSON round trip, spatial commands, presets, UV corners, slot rebinding, ambiguity and finite guards");
    }
}
