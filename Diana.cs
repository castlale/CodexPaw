using static CodexPaw.Crayon;

namespace CodexPaw;

sealed partial class Scene
{
    void DrawDiana(Pose p, Phase phase)
    {
        float breath = (float)Math.Sin(p.Time*2.3), tilt = p.GazeX*3;
        float lift = p.Lift;
        float bounce = (p.Left+p.Right)*1.4f + breath*1.3f - lift*3;
        if (phase == Phase.Thinking) tilt -= 4;
        if (p.Sleep) { bounce += 7; tilt = 6; }
        var head = g.Save();
        g.TranslateTransform(160 + p.GazeX*3, 149 + bounce);
        g.RotateTransform(tilt);
        g.TranslateTransform(-160,-149);
        // Use the portrait's 400-unit coordinate system for the head.
        g.TranslateTransform(50,38);
        g.ScaleTransform(.55f,.55f);
        Portrait(p,phase,breath);
        g.Restore(head);

        Patch(Denim,4.1f, 96,186, 115,172,203,173,218,187, 228,196,223,221,223,231,
            180,235,131,232,90,232, 92,210,83,197,96,186);
        Line(Outline,4,158,197,159,208,157,221,158,231);
        Desk(p);
        float leftX = 87 + (30-87)*lift, leftY = 217+13*p.Left - lift*88;
        var center = p.MouseCenter;
        float rightX = 193 + (center.X-1-193)*p.Mouse;
        float rightY = 218 + (center.Y-19-218)*p.Mouse + 13*p.Right*(1-p.Mouse);
        rightX += (286-rightX)*lift;
        rightY += (133-rightY)*lift;
        Sleeve(-1,leftX,leftY,lift);
        Sleeve(1,rightX,rightY,lift);

        var collar = g.Save();
        g.TranslateTransform(0,bounce*.45f);
        g.TranslateTransform(50,38);
        g.ScaleTransform(.55f,.55f);
        Patch(PortraitInk,0, 105,272, 107,261,127,258,154,249,
            171,254,205,255,224,251, 264,242,285,251,284,265,
            282,286,275,293,282,320, 278,346,244,345,190,341,
            157,338,128,333,121,314, 115,307,105,283,105,272);
        Line(Outline,5,110,270,108,292,120,309,125,322);
        Line(Outline,5,279,253,281,266,280,277,279,284);
        Line(Outline,4,274,292,272,297,277,308,279,318);
        Line(Outline,4,125,322,157,338,243,346,279,331);
        g.Restore(collar);
        Cuff(-1,leftX,leftY,lift);
        Cuff(1,rightX,rightY,lift);

        if (lift>.6f)
        {
            Spark(39,94,9+breath*2);
            Spark(270,83,11-breath*2);
        }
        else if (phase is Phase.Waiting or Phase.Error)
        {
            Line(Honey,6,267,81,265,97);
            g.FillEllipse(Honey,261,102,6,6);
        }
    }

    void Portrait(Pose p, Phase phase, float breath)
    {
        float swing = 6*breath-8*p.GazeX;
        // The lower locks swing behind the arms. The crown, lashes, and mouth
        // use the original hand-drawn strokes in portrait coordinates.
        Patch(Hair,5.5f, 18,211, -7+swing,250,-19+swing,288,-14+swing,330,
            2,325,12,317,21,298, 41,330,73,346,135,326,
            191,310,234,317,264,331, 311,346,349,342,373,304,
            379,315,387,326,394,330, 423+swing,284,409+swing,247,392,211,
            317,174,99,169,18,211);
        Line(Outline,4.3f,69,267,62,282,49,299,43+swing,312);
        Line(Outline,4.5f,327,267,337,282,349,306,355+swing,312);
        Patch(PortraitInk,0, 14,217, 22,192,45,161,60,130,
            83,99,99,79,116,62, 140,44,163,24,199,28,
            239,30,274,58,296,81, 328,117,363,163,394,214,
            374,223,323,263,272,291,
            273,278,293,240,244,248, 200,263,118,237,110,293,
            88,266,36,231,14,217);
        Line(Outline,3.2f,15,219,28,186,47,159,61,131,85,101,99,80,117,63);
        Line(Outline,3.2f,296,82,333,124,358,161,395,215);
        Line(Outline,4.2f,303,237,311,262,321,277,327+swing,287);
        Line(Outline,4.6f,328,248,330,262,341,283,348+swing,291);

        // Leave the real eyes untouched at rest. Separate textured lids let the
        // gaze follow the cursor without stretching the surrounding drawing.
        bool blink = p.Time%4.7<.13;
        bool thinking = phase is Phase.Thinking or Phase.Compact;
        bool worried = phase is Phase.Error or Phase.Interrupted;
        bool focused = phase is Phase.Editing or Phase.Tool || (phase==Phase.Idle && p.Typing);
        bool original = !p.Sleep && !p.Happy && !thinking && !focused && !worried &&
            phase is Phase.Idle or Phase.Offline;
        if (original && !blink && Math.Abs(p.GazeX)+Math.Abs(p.GazeY)<.02f)
            return;
        g.FillEllipse(Face,130,143,42,48);
        g.FillEllipse(Face,213,154,39,49);
        Patch(Face,0,129,130,133,124,153,142,164,162,157,176,129,152,129,130);
        Patch(Face,0,217,152,240,158,266,136,278,142,287,158,234,180,217,177,
            214,167,216,160,217,152);
        Patch(Hair,0,260,142,271,140,276,138,283,140,
            287,149,288,157,285,163, 280,164,276,164,271,164,269,155,264,150,260,142);
        Line(Outline,5,257,135,263,143,267,157,274,170);
        var look = g.Save();
        g.TranslateTransform(p.GazeX*7,p.GazeY*4);
        bool happy = p.Happy || phase==Phase.Done;
        if (happy)
        {
            Line(Outline,8,126,173,132,148,152,148,160,171);
            Line(Outline,8,212,175,219,151,243,151,249,176);
        }
        else if (p.Sleep || blink)
        {
            Line(Outline,7,127,166,134,177,147,178,156,170);
            Line(Outline,7,217,176,226,184,239,183,247,170);
        }
        else if (worried)
        {
            Line(Outline,6,132,148,143,148,150,138,158,133);
            Line(Outline,6,211,133,221,140,229,146,244,147);
            g.FillEllipse(Outline,137,158,16,26);
            g.FillEllipse(Outline,217,159,16,26);
        }
        else if (thinking)
        {
            Line(Outline,5,135,143,145,139,153,139,163,144);
            Line(Outline,6,211,135,218,128,231,126,239,129);
            g.FillEllipse(Outline,147,148,17,29);
            g.FillEllipse(Outline,227,145,17,30);
        }
        else if (focused)
        {
            Line(Outline,7,128,152,137,156,143,160,159,161);
            Line(Outline,8,216,164,227,163,239,159,249,154);
            g.FillEllipse(Outline,140,158,16,26);
            g.FillEllipse(Outline,220,160,16,26);
        }
        else if (phase==Phase.Waiting)
        {
            g.FillEllipse(Outline,132,148,19,37);
            g.FillEllipse(Outline,219,157,20,37);
            Line(Outline,6,125,134,139,123,149,123,157,133);
            Line(Outline,6,218,139,229,128,243,127,252,138);
        }
        else
        {
            Patch(PortraitInk,0, 131,125, 139,121,173,165,149,187,
                128,198,131,156,138,149, 142,142,128,135,131,125);
            Patch(PortraitInk,0, 216,155, 240,158,267,133,280,142,
                285,155,256,164,243,170, 238,199,227,204,216,196,
                213,181,215,163,216,155);
        }
        g.Restore(look);
        if (original) return;
        g.FillEllipse(Face,161,195,58,36);
        if (happy)
        {
            g.FillEllipse(Blush,121,183,28,12);
            g.FillEllipse(Blush,231,185,28,12);
            Patch(Blush,5,168,199,175,202,193,204,208,198,
                204,228,179,237,168,199);
        }
        else if (p.Sleep) Line(Outline,5,174,213,198,213);
        else if (worried) Line(Outline,6,170,219,180,200,193,200,205,217);
        else if (thinking) Line(Outline,5,183,214,191,212,195,217,202,213);
        else if (focused) Line(Outline,5,170,211,201,209);
        else g.FillEllipse(Outline,181,204,13,16);
    }

    void Sleeve(int side, float x, float y, float lift)
    {
        var state = g.Save();
        // Shoulder and wrist set the sleeve's axis. The elbow bulges outward
        // while typing, then straightens out as both arms go up.
        float shoulder = 159+side*43;
        float dx=x-side*lift*12-shoulder, dy=y-15+33*lift-198;
        float len=MathF.Sqrt(dx*dx+dy*dy);
        float bow = (1-lift)*(side<0 ? 26 : 35-26*Math.Clamp((x-193)/68,0,1));
        g.TranslateTransform(shoulder,198);
        g.ScaleTransform(side,1);
        g.RotateTransform(MathF.Atan2(dy,dx*side)*180/MathF.PI);
        g.ScaleTransform(1,1+lift*.32f);
        Patch(side<0 ? Blue : RightBlue,3.5f,
            -6,-11, 4,-18, len*.4f+bow,-24-bow*.54f, len+bow*.75f,-17,
            len+bow+9,-11, len+bow+5,13, len+6,21,
            len*.6f,24, len*.31f,18, -6,17, -13,16,-14,-5,-6,-11);
        Line(Outline,2.2f,len+bow*.75f,-16,len+bow+5,-11,len+bow+6,1,len+bow+2,8);
        g.Restore(state);
    }

    void Cuff(int side, float x, float y, float lift)
    {
        var state = g.Save();
        g.TranslateTransform(x-side*lift*12,y-15+33*lift);
        g.RotateTransform(-side*(12+139*lift));
        Patch(side<0 ? Blue : RightBlue,3, -22,-4, -23,-17,19,-20,23,-6, 28,6,18,14,0,14,
            -12,14,-25,10,-22,-4);
        Line(Outline,2.6f,-16,3,-8,-3,8,-6,17,2);
        Patch(Face,3.3f, -15,15, -15,1,7,-2,13,9, 22,25,11,31,6,24,
            2,28,-4,28,-6,23, -11,27,-17,24,-15,15);
        g.Restore(state);
    }

    void Desk(Pose p)
    {
        Patch(Sky,3.4f,35,217, 36,210,216,208,219,216, 224,228,233,260,225,267,
            195,271,36,270,25,268, 17,264,29,231,35,217);
        Patch(Paper,3.4f,35,216, 49,211,197,210,218,214,
            223,226,230,254,226,259, 186,262,42,263,25,260,
            22,254,30,227,35,216);
        for(int row=0;row<3;row++)
        {
            float step=19.4f+row*.83f, y=216+14*row;
            for(int i=0;i<9;i++)
            {
                if(row==2 && i>1 && i<7) continue;
                float x=40+step*i-row*3.8f, w=step*(row==2 && i==1 ? 6 : 1);
                bool down=row==1 && (i==2 && p.Left>.45f || i==7 && p.Right>.45f);
                Brush color = down ? Mint : row==2 && i==1 ? Hair :
                    (row==0 && (i==0 || i==8)) || (row==1 && i==1) ? Sky : Paper;
                x+=1.25f*MathF.Sin(13*i+row*8);
                float yy=y+(down?2:0)+MathF.Sin(5*i+row)*1.2f;
                Patch(color,1.9f, x,yy, x+w*.3f,yy-1,x+w*.9f,yy-.5f,x+w-1,yy,
                    x+w,yy+3,x+w+1,yy+8,x+w,yy+11, x+w*.7f,yy+12,x+w*.2f,yy+12,x-1,yy+11,
                    x-2,yy+8,x-1,yy+4,x,yy);
            }
        }
        var state=g.Save();
        g.TranslateTransform(p.MouseCenter.X,p.MouseCenter.Y);
        Patch(p.Click ? Mint : Paper,3.6f, -23,10, -25,-10,-17,-23,-2,-24,
            15,-25,24,-8,24,10, 24,32,-22,31,-23,10);
        Line(Outline,2.5f,-2,-22,0,-6);
        Line(Outline,5,0,-6,1,1);
        g.Restore(state);
    }

    void Spark(float x,float y,float r)
    {
        Line(Honey,3.5f,x,y-r,x+1,y-3,x+2,y-2,x+r,y,
            x+2,y+2,x+1,y+4,x,y+r, x-2,y+4,x-3,y+1,x-r,y,
            x-2,y-2,x-1,y-3,x,y-r);
    }
}
