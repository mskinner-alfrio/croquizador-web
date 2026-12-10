using System.IO;
using QRCoder;

namespace CroquizadorWpf;

public sealed class GeometryPrintBlock
{
    public const double Width=450,CodeFont=10.5,CodeLeading=13;
    public string Code { get; }
    public string[] Lines { get; }
    public bool[][] Modules { get; }
    public double QrSize { get; }
    public double Height { get; }
    public double CodeOffset=>43;
    public double CodeXOffset=>QrSize+32;
    public GeometryPrintBlock(Part part,bool fullPage=false)
    {
        Code=GeometryCode.Encode(part);
        try
        {
            using var qr=QRCodeGenerator.GenerateQrCode(Code,QRCodeGenerator.ECCLevel.M);
            if(qr.Version>20&&!fullPage)throw new PdfLayoutException("El QR necesita una hoja de intercambio independiente.");
            Modules=qr.ModuleMatrix.Select(row=>row.Cast<bool>().ToArray()).ToArray();
        }
        catch(QRCoder.Exceptions.DataTooLongException)
        {
            if(!fullPage)throw new PdfLayoutException("El código necesita hojas de intercambio independientes.");
            Modules=[];
        }
        // At least 25 mm overall; larger matrices keep modules >= 0.30 mm on A4.
        QrSize=Modules.Length==0?0:Math.Max(142,Modules.Length*1.7);
        int columns=(int)Math.Floor(((fullPage?1560:Width)-CodeXOffset-16)/(CodeFont*.6));
        if(columns<20)throw new PdfLayoutException("El código y QR necesitan una hoja independiente.");
        Lines=Enumerable.Range(0,(Code.Length+columns-1)/columns).Select(i=>Code.Substring(i*columns,Math.Min(columns,Code.Length-i*columns))).ToArray();
        Height=Math.Max(230,Math.Max(43+QrSize+20,CodeOffset+Lines.Length*CodeLeading)+34);
    }
}
