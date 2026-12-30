using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CroquizadorWpf;

public sealed class CadModel
{
    public Dictionary<string,CadProjection> Views { get; set; } = new();
    public string Engine { get; set; } = "";
    public CadStatistics Stats { get; set; } = new();
    public double[][][] Visible { get; set; } = [];
    public double[][][] Hidden { get; set; } = [];
    public double[][][] ThreadVisible { get; set; } = [];
    public double[][][] ThreadCurves { get; set; } = [];
    public double[][] Vertices { get; set; } = [];
    public int[] Indices { get; set; } = [];
}
public sealed class CadProjection
{
    public double[][][] Visible { get; set; } = [];
    public double[][][] Hidden { get; set; } = [];
    public double[][][] ToothAxialEdges { get; set; } = [];
}
public sealed class CadStatistics
{
    public bool Valid { get; set; }
    public int SolidCount { get; set; }
    public double Volume { get; set; }
    public string[] Operations { get; set; } = [];
    public int ThreadSymbolCount { get; set; }
}

public static class CadModelService
{
    static string? cachedKey;
    static CadModel? cached;
    static readonly object Gate = new();
    public static CadModel Build(Part part)
    {
        // Reject invalid document geometry before invoking the CAD worker.
        GeometryCode.Validate(part);
        foreach(var e in part.Elements)Check(ShaftSurfaceGeometry.Validate(part,e));
        foreach(var s in part.SetScrews)Check(MachiningGeometry.ValidateScrew(part,s));
        foreach(var h in part.ExtraHoles)Check(MachiningGeometry.ValidateHole(part,h));
        foreach(var k in part.ShaftKeyways)Check(MachiningGeometry.ValidateShaftKeyway(part,k));
        foreach(var r in part.Recesses)Check(MachiningGeometry.ValidateRecess(part,r));
        if(part.DocumentType=="shaft")Check(MainWindow.ValidateInteriorKeyway(part));
        var request=System.Text.Json.Nodes.JsonNode.Parse(CatalogStore.SerializeDocument(part))!;
        ChainRows.Split(part,request);
        // Transient geometry hints, never stored as redundant document coordinates.
        request["KeywayEndCaps"]=JsonSerializer.SerializeToNode(part.ShaftKeyways.Select(k=>{var c=MaterialGeometry.KeywayCaps(part,k);return new[]{c.Left,c.Right};}).ToArray());
        string json=request.ToJsonString();
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        lock(Gate)
        {
            if(cachedKey==key && cached is not null)return cached;
            string engine=CadRuntimeService.EnsureEngine();
            string work=Path.Combine(Path.GetTempPath(),"CroquizadorCad",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                string input=Path.Combine(work,"document.json"),output=Path.Combine(work,"geometry.json");
                File.WriteAllText(input,json,new UTF8Encoding(false));
                var info=new ProcessStartInfo(engine){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=work};
                info.Environment["PYTHONIOENCODING"]="utf-8";
                info.ArgumentList.Add(input);info.ArgumentList.Add(output);
                using var process=Process.Start(info)??throw new InvalidOperationException("No se pudo iniciar el motor 3D.");
                var errors=process.StandardError.ReadToEndAsync();var stdout=process.StandardOutput.ReadToEndAsync();
                if(!process.WaitForExit(180000)){process.Kill(true);throw new InvalidOperationException("El modelo tardó más de tres minutos en construirse. Revisa la geometría de la pieza.");}
                Task.WaitAll(errors,stdout);
                if(process.ExitCode!=0 || !File.Exists(output))throw new InvalidOperationException("No se pudo construir el sólido 3D:\n"+errors.Result.Trim());
                var result=JsonSerializer.Deserialize<CadModel>(File.ReadAllText(output),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidOperationException("Respuesta CAD vacía.");
                if(!result.Stats.Valid || result.Stats.SolidCount!=1 || result.Visible.Length==0 || result.Vertices.Length==0)throw new InvalidOperationException("El motor no obtuvo un sólido válido y proyectable.");
                cachedKey=key;cached=result;return result;
            }
            finally {try{Directory.Delete(work,true);}catch(IOException){ }catch(UnauthorizedAccessException){ }}
        }
    }
    static void Check(GeometryValidation result){if(!result.IsValid)throw new InvalidOperationException(result.Message);}
}
