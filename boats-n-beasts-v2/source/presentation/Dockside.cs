using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    readonly record struct Story(int Id,string Speaker,string First,string Second);
    readonly List<Story> stories=new();
    int story,heard;
    bool Unread(Story line)=>(heard&line.Id)==0;

    void Welcome(bool returning)
    {
        sea.Home(chart.Seen,SongKnown,returning);
        stories.Clear();
        if (playtest) return;
        if ((chart.Seen&Isle.Moonwell)!=0)
            stories.Add(new(1,"Nell","I lit the blue lamp with a drop of moonlight.","Hear it hum? The low bell knows that tune."));
        if ((chart.Seen&Isle.Glass)!=0)
            stories.Add(new(2,"Nell","The gull brought me a sliver of violet glass.","I can see a crown in it when I face the rising sun."));
        if ((chart.Seen&Isle.Crown)!=0)
            stories.Add(new(4,"Nell","We used to call that crown a nest.","Each point once held a little piece of sky."));
        if (rayHome)
            stories.Add(new(8,"Nell","Your friend spent the night above my chimney.","For once the gull had to share the warm spot."));
        if (chart.Seen==Isle.All)
            stories.Add(new(16,"Nell","Three lights, just like the night we lost the stars.","Follow the moon’s note to the glass, then the crown."));
        if (SongKnown)
            stories.Add(new(32,"Mara","I heard our bells across the fog and followed them home.","Your keel brought the last note all the way to the pier."));
        if (stars) stories.Add(new(64,"Mara","We thought the stars had fallen into the sea.","They came here to hatch. I saw the little one rise."));
        SelectStory();
    }

    void SelectStory()
    {
        story=stories.FindLastIndex(Unread);
        if (story<0) story=stories.Count-1;
    }

    void ReadStory()
    {
        if (!Unread(stories[story])) return;
        heard|=stories[story].Id;
        Save();
    }

    void Talk()
    {
        ReadStory();
        Show(Page.Talk);
        if (stories.Exists(Unread)) selection=1;
    }

    void EndTalk()
    {
        SelectStory();
        Show(Page.Port);
    }

    void DrawStory()
    {
        var line=stories[story];
        DrawRect(Canvas,new Color(Ink,.16f));
        var speaker=Archipelago.Harbor.Position+(line.Speaker=="Mara"
            ? new System.Numerics.Vector2(158,321):new System.Numerics.Vector2(148,225));
        Diamond(sea.Project(speaker,1.54f+.06f*Mathf.Sin(sea.Clock*3)),10,Gold);
        Plate(new(42,174,678,550),new Color(Ink,.96f),Gold);
        Compass(381,257,34);
        Text(line.Speaker,381,348,40,Gold,title);
        Text(line.First,381,425,20,Cream);
        Text(line.Second,381,468,20,Cream);
        Button("Back to port",381,564,EndTalk,356);
        if (stories.Count>1)
        {
            int next=stories.FindLastIndex(Unread);
            if (next<0) next=(story+stories.Count-1)%stories.Count;
            var other=stories[next];
            Button((Unread(other)?"New from ":"More from ")+other.Speaker,381,644,()=>{
                story=next;
                ReadStory();
                if (!stories.Exists(Unread)) selection=0;
            },356);
        }
    }
}
