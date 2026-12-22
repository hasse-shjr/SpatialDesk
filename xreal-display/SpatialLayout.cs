using System;

// Serializable geometry is independent of pointer, keyboard, phone and video lifetime.
[Serializable]
public sealed class SpatialPanelLayout
{
    public string spatialID;
    public int stream;
    public float azimuth, elevation, distance, width, yaw, pitch;
    public bool shown, groupMember, locked;
    internal SpatialPanelLayout Copy() => (SpatialPanelLayout)MemberwiseClone();
    internal void RestoreGeometry(SpatialPanelLayout from)
    {
        azimuth=from.azimuth; elevation=from.elevation; yaw=from.yaw; pitch=from.pitch;
        width=from.width; distance=from.distance; shown=from.shown;
    }
    public string bundleID, title;
    public long windowID;
    public long updatedUtcMs;

    internal bool Valid => !string.IsNullOrEmpty(spatialID) && spatialID.Length <= 80
        && stream >= 0 && stream <= 15 && In(azimuth,-180,180) && In(elevation,-85,85)
        && In(distance,0.4f,10) && In(width,0.1f,4) && In(yaw,-85,85) && In(pitch,-85,85)
        && (bundleID?.Length ?? 0) <= 512 && (title?.Length ?? 0) <= 4096;

    internal static bool In(float value, float lo, float hi) => value >= lo && value <= hi;

    // Unit Quad, front at -Z. Keep local direction unnormalised so t remains
    // comparable across panels with different scales, even within a layout update.
    internal static bool Intersect(float x,float y,float z,float dx,float dy,float dz,
                                   float nearest,out float distance,out float u,out float v)
    {
        distance=u=v=0;
        if (!(z<0 && dz>0) || !float.IsFinite(dz)) return false;
        distance=-z/dz;
        return distance>0 && distance<nearest && TryUV(x+distance*dx,y+distance*dy,out u,out v);
    }

    // Each visible quad contributes at most one positive, world-space ray
    // distance. Keep the closest two so an ambiguous pair behind a nearer
    // window cannot block it, regardless of iteration order.
    internal struct RayHits
    {
        float nearest, second, hitU, hitV;
        int stream;

        internal void Consider(int slot,float x,float y,float z,float dx,float dy,float dz)
        {
            if(!Intersect(x,y,z,dx,dy,dz,second>0 ? second : float.PositiveInfinity,
                          out float t,out float u,out float v)) return;
            if(nearest>0 && t>=nearest) { second=t; return; }
            second=nearest;
            nearest=t; stream=slot; hitU=u; hitV=v;
        }

        internal bool Resolve(out int slot,out float u,out float v)
        {
            // Match WorkflowCheck's 10 micrometre ambiguity threshold.
            if(nearest<=0 || stream<0 || (second>0 && second-nearest<.00001f))
            {
                slot=-1; u=v=0;
                return false;
            }
            slot=stream; u=hitU; v=hitV;
            return true;
        }
    }

    internal static bool TryUV(float localX, float localY, out float u, out float v)
    {
        u = localX + 0.5f;
        v = 0.5f - localY;
        return In(u,0,1) && In(v,0,1);
    }

    internal void Preset(string preset, float baseAngle, float baseElevation=0)
    {
        if (locked) return;
        bool central = baseAngle == 0;
        azimuth = preset == "wide" ? baseAngle * 1.5f : baseAngle;
        elevation = baseElevation;
        yaw = pitch = 0;
        distance = 2;
        width = preset == "focus" ? (central ? 1.3f : 0.65f) : 0.9f;
        shown = true;
    }

    internal float LimitGroupStep(float step) => Math.Clamp(step,-180-azimuth,180-azimuth);

    internal bool Edit(string action, float x, float y)
    {
        if (locked || !In(x,-360,360) || !In(y,-360,360)) return false;
        switch (action)
        {
            case "move":
                azimuth = Math.Clamp(azimuth+x,-180,180);
                elevation = Math.Clamp(elevation+y,-85,85);
                break;
            case "depth": distance = Math.Clamp(distance+x,0.4f,10); break;
            case "size": width = Math.Clamp(width+x,0.1f,4); break;
            case "rotate":
                yaw = Math.Clamp(yaw+x,-85,85);
                pitch = Math.Clamp(pitch+y,-85,85);
                break;
            case "hide": shown = false; break;
            case "show": shown = true; break;
            default: return false;
        }
        return true;
    }
}

[Serializable]
public sealed class SpatialLayout
{
    public int version;
    public string name;
    public SpatialPanelLayout[] panels;

    // The supervised desk binds three fixed roles again on every launch.
    // A saved geometry file cannot choose an app, window, grant or lock.
    internal void CheckDeskGeometry()
    {
        Validate();
        if(panels.Length!=3) throw new FormatException("Expected three local panels");
        foreach(var row in panels)
            if(row.stream>2 || !string.IsNullOrEmpty(row.bundleID) || !string.IsNullOrEmpty(row.title) ||
               row.windowID!=0 || row.locked)
                throw new FormatException("Expected local geometry only");
    }

    internal void Validate()
    {
        if (version != 1) throw new FormatException("Unsupported layout version: "+version+" (expected 1)");
        if (string.IsNullOrEmpty(name) || name.Length > 80 || panels == null || panels.Length > 16)
            throw new FormatException("Invalid layout header");
        for (int i=0; i<panels.Length; ++i)
        {
            var saved = panels[i];
            if (saved == null || !saved.Valid) throw new FormatException("Invalid panel");
            // Check both generations before Write rotates a valid primary into .bak.
            // A transient window ID alone cannot rebind a slot after a restart.
            bool bound=!string.IsNullOrEmpty(saved.bundleID);
            if (!bound && saved.windowID!=0)
                throw new FormatException("保存対象のアプリを識別できません。再選択してください");
            for (int j=0;j<i;j++)
            {
                if (panels[j].spatialID==saved.spatialID || panels[j].stream==saved.stream)
                    throw new FormatException("Duplicate panel");
                if (bound && panels[j].bundleID==saved.bundleID && panels[j].title==saved.title)
                    throw new FormatException("同名の対象があります。Macで対象を再選択してください");
            }
        }
    }

    // Only apply geometry to existing, explicitly captured slots. No capture is started on load.
    // If the saved bundle/title occurs more than once, a human must resolve it before loading.
    internal int[] Resolve(SpatialPanelLayout[] current)
    {
        Validate();
        if (current == null || panels.Length != current.Length)
            throw new FormatException("The saved panel count differs from the current workspace");
        var result = new int[panels.Length];
        var used = new bool[current.Length];
        for (int i=0; i<panels.Length; ++i)
        {
            var saved = panels[i];
            int match = -1;
            bool bound = !string.IsNullOrEmpty(saved.bundleID);
            for (int j=0; j<current.Length; ++j)
            {
                bool same = bound ? current[j].bundleID == saved.bundleID && current[j].title == saved.title :
                    current[j].spatialID == saved.spatialID;
                if (!same) continue;
                if (match >= 0) throw new FormatException("同名の対象があります。Macで対象を再選択してください");
                match = j;
            }
            if (match < 0 || used[match]) throw new FormatException("Macで保存時の対象を再選択してください");
            used[match] = true;
            result[i] = match;
        }
        return result;
    }
}
