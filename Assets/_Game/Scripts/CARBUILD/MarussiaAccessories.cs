using UnityEngine;

public sealed partial class MarussiaGarage
{
    public Material windowGlass;
    private readonly Transform[] glass = new Transform[2], signals = new Transform[4], warnings = new Transform[4];
    private readonly CarPart[] cranks = new CarPart[2], visors = new CarPart[2], mirrors = new CarPart[2];
    private readonly float[] opening = new float[2];
    private readonly bool[] visorDown = new bool[2];
    private float cabinTemperature=18;
    private Vector2 view;
    private AudioSource cassette;
    private AudioClip music;
    private Camera rearView;
    private RenderTexture mirrorView;
    private int mirrorIndex=-1;
    private float nextReflection;

    private void BuildAccessories()
    {
        for (int i=0;i<2;i++)
        {
            string suffix=i==0?" П":" Л";
            int side=i==0?1:-1;
            cranks[i]=Part("Ручка стекла"+suffix);
            visors[i]=Part("Козырёк"+suffix);
            mirrors[i]=Part("Зеркало"+suffix);
            Shape(cranks[i].transform,"Набалдашник",new Vector3(-side*.026f,.044f,0),Vector3.one*.034f,Black,PrimitiveType.Sphere);
            glass[i]=Shape(frame,"Боковое стекло"+suffix,new Vector3(side*.786f,.46f,-2.083f),
                new Vector3(.007f,.39f,.754f),Steel);
            var pane=glass[i].GetComponent<Renderer>();
            pane.enabled=windowGlass;
            if (windowGlass) pane.sharedMaterial=windowGlass;
            Shape(glass[i],"Кромка",Vector3.up*.49f,new Vector3(1,.018f,1),Steel);
            for (int end=0;end<2;end++)
            {
                signals[i*2+end]=Shape(frame,"Указатель",end==0 ? new Vector3(.631f*side,.07f,.022f) : new Vector3(.868f*side,.204f,-3.947f),
                    new Vector3(end==0?.218f:.096f,end==0?.063f:.095f,.006f),new Color(1,.39f,.015f));
                signals[i*2+end].gameObject.SetActive(false);
            }
        }
        for (int i=0;i<4;i++)
            warnings[i]=Shape(Part("Комбинация приборов").transform,"Лампа",
                new Vector3(-.045f+i*.03f,-.072f,-.033f),new Vector3(.013f,.009f,.004f),i==3?Color.green:Color.red);

        if (!Application.isPlaying) return;
        // A short original loop. No audio files are added to the repository.
        int[] notes={57,60,64,67,69,67,64,60,53,57,60,64,55,59,62,67};
        const int beat=6000;
        var samples=new float[beat*notes.Length];
        for (int i=0;i<samples.Length;i++)
        {
            float t=(i%beat)/24000f;
            float phase=t*2*Mathf.PI*440*Mathf.Pow(2,(notes[i/beat]-69)/12f);
            samples[i]=Mathf.Sin(t*4*Mathf.PI)*(.16f*Mathf.Sin(phase)+.055f*Mathf.Sin(phase*.5f));
        }
        music=AudioClip.Create("Marussia • tape",samples.Length,1,24000,false);
        music.SetData(samples,0);
        cassette=radio.gameObject.AddComponent<AudioSource>();
        cassette.playOnAwake=false;
        cassette.clip=music;
        cassette.loop=true;
        cassette.spatialBlend=1;
    }

    private void AccessoriesInput()
    {
        int side=Input.GetKey(KeyCode.RightShift)?1:0;
        if (Input.GetKeyDown(KeyCode.Z)) visorDown[side]=!visorDown[side];
        if (cranks[side].isBolted)
        {
            float input=(Input.GetKey(KeyCode.DownArrow)?1:0)-(Input.GetKey(KeyCode.UpArrow)?1:0);
            opening[side]=Mathf.Clamp01(opening[side]+input*Time.deltaTime*.52f);
        }
        if (Input.GetKeyDown(KeyCode.N)) mirrorIndex=mirrorIndex==1?-1:mirrorIndex+1;
        if (!shifting)
        {
            view.x=Mathf.Clamp(view.x+Input.GetAxis("Mouse X")*1.6f,-115,115);
            view.y=Mathf.Clamp(view.y-Input.GetAxis("Mouse Y")*1.6f,-49,55);
            if (Input.GetMouseButtonDown(2)) view=Vector2.zero;
        }
    }

    private void AccessoriesTick(bool power)
    {
        for (int i=0;i<2;i++)
        {
            if (visors[i].IsAttached) visors[i].transform.localRotation=Quaternion.Euler(visorDown[i]?0:84,0,0);
            if (cranks[i].IsAttached) cranks[i].transform.localRotation=Quaternion.Euler(opening[i]*1260,0,0);
            Vector3 p=glass[i].localPosition;
            p.y=glassRestHeight[i]-(coachwork ? .454f : .396f)*opening[i];
            if (coachwork)
            {
                // The side window follows the sloping roof when closed and
                // straightens to clear the outer door skin as it descends.
                float side=i==0?1:-1;
                float down=opening[i];
                float clearance=.02f*Mathf.Min(1f,18f*down)*(1f-down);
                float track=.112f*down+.207f*down*(1f-down);
                p.x=side*(glassRestWidth[i]+track+clearance);
                glass[i].localRotation=Quaternion.AngleAxis(-side*25f*down,Vector3.forward);
            }
            glass[i].localPosition=p;
            bool blink=power && indicator==(i==0?1:-1) && Time.time%1<.5f;
            signals[i*2].gameObject.SetActive(blink);
            signals[i*2+1].gameObject.SetActive(blink);
        }
        warnings[0].gameObject.SetActive(power && state.litres[1]<2);
        warnings[1].gameObject.SetActive(power && state.warmth>111);
        warnings[2].gameObject.SetActive(power && (!running || state.battery<.3f));
        warnings[3].gameObject.SetActive(power && indicator!=0 && Time.time%1<.5f);
        var key=Part("Ключ зажигания");
        if (key.IsAttached) key.transform.localRotation=Quaternion.Euler(0,0,starter?-65:running?-35:0);
        bool heating=fan && power && Fixed("Печка");
        float warmth=heating?Mathf.Clamp((state.warmth-18)*.23f,0,17):0;
        cabinTemperature=Mathf.MoveTowards(cabinTemperature,18+warmth/(1+opening[0]+opening[1]),Time.deltaTime*(heating?.38f:.13f));
        if (power && tape && radio.isBolted) { if (!cassette.isPlaying) cassette.Play(); }
        else if (cassette.isPlaying) cassette.Pause();
        if (rearView) rearView.enabled=false;
        if (!driving || mirrorIndex<0 || !mirrors[mirrorIndex].isBolted || Time.time<nextReflection) return;
        // Only the selected mirror is rendered, at most eight frames per second.
        if (!rearView)
        {
            mirrorView=new RenderTexture(256,128,24);
            rearView=new GameObject("Marussia • зеркало").AddComponent<Camera>();
            rearView.transform.SetParent(frame,false);
            rearView.targetTexture=mirrorView;
            rearView.nearClipPlane=.07f;
            rearView.farClipPlane=65;
            rearView.fieldOfView=49;
            rearView.allowMSAA=false;
        }
        rearView.transform.localPosition=new Vector3(mirrorIndex==0?.968f:-.968f,.262f,-1.77f);
        rearView.transform.localRotation=Quaternion.Euler(5,mirrorIndex==0?169:191,0);
        rearView.enabled=true;
        nextReflection=Time.time+.125f;
    }

    private void OnDestroy()
    {
        if (mirrorView) { mirrorView.Release(); Destroy(mirrorView); }
        if (music) Destroy(music);
        if (rattleClip) Destroy(rattleClip);
        if (motorClip) Destroy(motorClip);
        foreach (var mat in palette.Values)
            if (mat)
            {
                if (Application.isPlaying) Destroy(mat);
                else DestroyImmediate(mat);
            }
    }
}
