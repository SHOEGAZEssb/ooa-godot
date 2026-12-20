namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareObjectPixels(OracleGame game, BraceletRom native, LinkCollisionRom graphics,
        Texture2D texture, Vector2 offset, int slot, string context, int? tileBase)
    {
        int pointer=native.ReadNativeByte(slot+0x1e)|(native.ReadNativeByte(slot+0x1f)<<8);
        CompareOamPixels(game, graphics, texture, offset, context, pointer,
            tileBase ?? native.ReadNativeByte(slot+0x1d), native.ReadNativeByte(slot+0x1c));
    }

    private static void CompareOamPixels(OracleGame game, LinkCollisionRom graphics,
        Texture2D texture, Vector2 offset, string context, int pointer, int tileBase, int oamFlags)
    {
        using Image actual=texture.GetImage();
        var source=ValidationRom.LoadCleanUs(game);
        int baseBank = game == OracleGame.Ages ? 0x13 : 0x12;
        int at=(baseBank+(pointer>>14))*0x4000+(pointer&0x3fff),count=source.Span[at];
        int width=actual.GetWidth(),height=actual.GetHeight();
        var expected=new Color[width*height];
        // decode executed OAM against native-loaded VRAM/palettes, independently of generated PNGs.
        for(int cell=count-1;cell>=0;cell--)
        {
            int row=at+1+cell*4,flags=source.Span[row+3]^oamFlags;
            int tile=(source.Span[row+2]+tileBase)&0xfe;
            int originX=unchecked((sbyte)source.Span[row+1])-8-(int)offset.X;
            int originY=unchecked((sbyte)source.Span[row])-16-(int)offset.Y;
            FailIf(originX<0 || originX+8>width || originY<0 || originY+16>height,
                $"{context}: native OAM exceeds sprite bounds/offset.");
            for(int y=0;y<16;y++)for(int x=0;x<8;x++)
            {
                int sourceY=(flags&0x40)==0?y:15-y,bit=(flags&0x20)==0?7-x:x;
                int gfx=0x8000+tile*16+sourceY*2,bank=(flags>>3)&1;
                int shade=((graphics.VramByte(bank,gfx)>>bit)&1)|(((graphics.VramByte(bank,gfx+1)>>bit)&1)<<1);
                if(shade==0)continue;
                int colorAt=0xdec0+(flags&7)*8+shade*2;
                int rgb=graphics.BankByte(2,colorAt)|(graphics.BankByte(2,colorAt+1)<<8);
                expected[(originY+y)*width+originX+x]=new((rgb&31)/31f,((rgb>>5)&31)/31f,((rgb>>10)&31)/31f);
            }
        }
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            Color observed=actual.GetPixel(x,y),wanted=expected[y*width+x];
            FailIf(Math.Abs(observed.A-wanted.A)>1f/255 || wanted.A!=0 &&
                (Math.Abs(observed.R-wanted.R)>1f/255 || Math.Abs(observed.G-wanted.G)>1f/255 || Math.Abs(observed.B-wanted.B)>1f/255),
                $"{context}: sprite pixel({x},{y})={observed}, clean-US OBJ={wanted}.");
        }
    }
}
