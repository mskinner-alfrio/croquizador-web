using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

/// <summary>Explicit diagnostic mode. Does not load or migrate the user's catalog/settings.</summary>
internal static class PackageVerification
{
    public static int Run(string requested)
    {
        if(!Path.IsPathFullyQualified(requested)||Directory.Exists(requested)||File.Exists(requested))return 2;
        string root=Path.GetFullPath(requested);Directory.CreateDirectory(root);
        var log=new List<string>();MainWindow? window=null;
        void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);log.Add("OK "+message);}
        try
        {
            Require(CadRuntimeService.IsEmbedded,"Motor CAD realmente integrado en el EXE");
            Require(!Directory.Exists(Path.Combine(AppContext.BaseDirectory,"cad_engine")),"Sin carpeta cad_engine junto al EXE");
            CadRuntimeService.VerificationCacheRoot=Path.Combine(Path.GetTempPath(),"CEP-QA-"+Guid.NewGuid().ToString("N")[..8]);
            log.Add("Caché de diagnóstico: "+CadRuntimeService.VerificationCacheRoot);
            string engine=CadRuntimeService.EnsureEngine();Require(File.Exists(engine),"Preparación desde caché vacía");
            var stamp=File.GetLastWriteTimeUtc(engine);
            Require(CadRuntimeService.EnsureEngine()==engine&&File.GetLastWriteTimeUtc(engine)==stamp,"Reutilización de caché validada");
            var parallel=Task.WhenAll(Enumerable.Range(0,3).Select(_=>Task.Run(CadRuntimeService.EnsureEngine))).GetAwaiter().GetResult();
            Require(parallel.All(x=>x==engine),"Preparación concurrente segura");
            {
                var asmFolder=Path.Combine(root,"conjuntos");var asmStore=new AssemblyStore(asmFolder);
                Require(asmStore.NextCode()=="C-0001","Conjuntos: primer código C-0001");
                var asm=new SprocketAssembly{Code="C-0001",Name="Prueba",Machine="Máquina QA"};asm.Nodes.Add(new AssemblyNode{Kind="idler",Label="Tensor",Diameter=60,X=10,Y=20,Mark=1});
                asmStore.Upsert(asm);var back=asmStore.Load();
                Require(back.Count==1&&back[0].Nodes.Count==1&&back[0].Nodes[0].X==10&&back[0].Machine=="Máquina QA","Conjuntos: guardar y releer");
                Require(asmStore.NextCode()=="C-0002","Conjuntos: numeración siguiente");
                asmStore.Delete(asm.DocumentId);Require(asmStore.Load().Count==0,"Conjuntos: eliminar");
                var na=new AssemblyNode{Kind="idler",Diameter=100,X=0,Y=0};var nb=new AssemblyNode{Kind="idler",Diameter=100,X=300,Y=0};
                var ch=new AssemblyChain{Stops={new ChainStop{NodeId=na.Id},new ChainStop{NodeId=nb.Id}}};
                var lay=AssemblyChainGeometry.Layout(ch,id=>id==na.Id?na:id==nb.Id?nb:null,_=>null);
                Require(lay is not null&&Math.Abs(lay.Length-(600+Math.PI*100))<1e-6,"Cadenas: longitud de una transmisión de dos ruedas");
                var nt=new AssemblyNode{Kind="idler",Diameter=40,X=150,Y=-20};
                var tri=new AssemblyChain{Stops={new ChainStop{NodeId=na.Id},new ChainStop{NodeId=nb.Id},new ChainStop{NodeId=nt.Id}}};
                AssemblyNode? Find(string id)=>id==na.Id?na:id==nb.Id?nb:id==nt.Id?nt:null;
                var auto=AssemblyChainGeometry.Layout(tri,Find,_=>null);tri.Stops[2].Side="in";var pushedIn=AssemblyChainGeometry.Layout(tri,Find,_=>null);
                Require(auto is not null&&pushedIn is not null&&Math.Abs(auto.Length-pushedIn.Length)>1,"Cadenas: el lado del tensor se puede forzar");
                var ph=new AssemblyPhoto{X=10,Y=20,Width=400,CropX=.25,CropY=.1,CropW=.5,CropH=.6};var pa=new System.Windows.Point(60,70);var pb=new System.Windows.Point(160,70);
                Require(AssemblyPhotoGeometry.Calibrate(ph,pa,pb,50)&&Math.Abs(ph.Width-200)<1e-9&&Math.Abs(ph.X-35)<1e-9&&Math.Abs(ph.Y-45)<1e-9,"Foto de fondo: escala con dos puntos y medida real");
                Require(AssemblyPhotoGeometry.Visible(ph,.5)==new System.Windows.Rect(85,55,100,60),"Foto de fondo: el recorte no mueve la foto");
                string moveRoot=Path.Combine(root,"prueba-conjuntos-carpetas");var svc=new DataStorageService(Path.Combine(moveRoot,"settings.json"),Path.Combine(moveRoot,"origen"),Path.Combine(moveRoot,"no-existe.json"));svc.Initialize();
                string sample=Path.Combine(moveRoot,"foto.png");var dot=System.Windows.Media.Imaging.BitmapSource.Create(4,2,96,96,System.Windows.Media.PixelFormats.Bgr24,null,new byte[24],12);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(dot));using(var fs=File.Create(sample))enc.Save(fs);
                ph.Path=svc.Photos.Import(sample);new AssemblyStore(svc.Paths.Catalog).Upsert(new SprocketAssembly{Name="Con foto",Photo=ph});svc.ChangePaths(StoragePaths.Under(Path.Combine(moveRoot,"destino")));
                var moved=new AssemblyStore(svc.Paths.Catalog).Load().SingleOrDefault();
                Require(moved?.Photo is { } mp&&mp.Width==ph.Width&&mp.CropW==.5&&File.Exists(svc.Photos.Resolve(mp.Path))&&AssemblyPhotoLoader.Load(svc.Photos.Resolve(mp.Path)).PixelWidth==4,"Conjuntos: al cambiar la carpeta de datos viajan con su foto");
                var sheetDoc=new SprocketAssembly{Name="Hoja",Nodes=[new AssemblyNode{Kind="idler",X=0,Y=0,Mark=1},new AssemblyNode{Kind="idler",X=200,Y=0,Mark=2}],Photo=new AssemblyPhoto{X=-50,Y=-50,Width=300,CropX=.25,CropW=.5,Opacity=.5}};
                sheetDoc.Chains.Add(new AssemblyChain{Stops=sheetDoc.Nodes.Select(n=>new ChainStop{NodeId=n.Id}).ToList()});
                int ChainStrokes(PdfPage page)=>page.Content.Split("0.16863 0.22745 0.28235 RG").Length-1;
                var withPhoto=AssemblySheet.Pages(sheetDoc,_=>null,dot);var plain=AssemblySheet.Pages(sheetDoc,_=>null,null);
                Require(withPhoto.Count==1&&withPhoto[0].Images is { Count:1 } imgs&&imgs[0].Width==2&&withPhoto[0].Alphas!.Contains(500)&&ChainStrokes(withPhoto[0])==2,"PDF del conjunto: lleva la foto recortada, con su opacidad, y las cadenas");
                Require(plain.Count==1&&plain[0].Images!.Count==0&&ChainStrokes(plain[0])==2,"PDF del conjunto: sin foto salen solo los piñones y las cadenas");
                for(int i=0;i<60;i++)sheetDoc.Nodes.Add(new AssemblyNode{Kind="idler",X=i*80,Y=200,Mark=3+i});Require(AssemblySheet.Pages(sheetDoc,_=>null,null).Count==2,"PDF del conjunto: una lista larga sigue en otra hoja");
                var g1=new Part{DocumentId="g1"};g1.Elements.Add(new AxialElement{Type="crown",Family="gear",Module=2,Teeth=30});
                var g2=new Part{DocumentId="g2"};g2.Elements.Add(new AxialElement{Type="crown",Family="gear",Module=2,Teeth=20});
                var m1=new AssemblyNode{PartId="g1"};var m2=new AssemblyNode{PartId="g2"};
                Part? Res(AssemblyNode n)=>n.PartId=="g1"?g1:n.PartId=="g2"?g2:null;
                var snapped=AssemblyPlacement.Constrain(m2,new System.Windows.Point(53,4),[m1,m2],n=>30,Res,out var meshed);
                Require(Math.Abs((snapped-new System.Windows.Point(0,0)).Length-50)<1e-6&&meshed==m1,"Conjuntos: engranajes del mismo módulo encajan a su distancia");
                CheckMotionAndTransfer(root,sample,Require);
                var pushed=AssemblyPlacement.Constrain(nb,new System.Windows.Point(40,0),[na,nb],n=>n.Diameter/2,_=>null,out _);
                Require((pushed-new System.Windows.Point(0,0)).Length>=101-1e-6,"Conjuntos: una pieza no se monta sobre otra");
            }
            string license=Directory.GetFiles(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(engine))!,"licenses")).First();
            File.AppendAllText(license,"corrupt-cache-test");
            Require(CadRuntimeService.EnsureEngine()==engine&&Directory.GetDirectories(CadRuntimeService.VerificationCacheRoot,"*.incompleto-*").Length==1,"Caché dañada recuperada sin borrar archivos");
            var shaft=new Part{DocumentType="shaft",Code="E-0001",Bore=12,Keyway=false,Name="Prueba EXE único"};
            var a=new AxialElement{Diameter=35,Length=40};shaft.Elements.Add(a);shaft.Elements.Add(new AxialElement{Diameter=50,Length=80});shaft.Elements.Add(new AxialElement{Diameter=30,Length=35});
            shaft.ShaftKeyways.Add(new ShaftKeyway{ElementId=a.Id,Width=6,Depth=2,Length=20,LocalAxial=8});
            shaft.Elements[1].FlatEnabled=true;shaft.Elements[1].FlatRemaining=40;shaft.Elements[1].FlatAngle=90;
            shaft.Elements[2].ExternalThread=true;shaft.Elements[2].ThreadPitch=2;shaft.Elements[2].ThreadKind="Paso fino";shaft.Elements[2].ThreadLeftHand=true;
            var model=CadModelService.Build(shaft);Require(model.Stats.Valid&&model.Stats.SolidCount==1&&model.Visible.Length>0,"CAD real, agujero y chavetero del eje");
            var joined=new Part{DocumentType="shaft",Bore=0,Keyway=false,Elements=[new AxialElement{Diameter=40,Length=30},new AxialElement{Diameter=40,Length=30}]};
            joined.ShaftKeyways.Add(new ShaftKeyway{ElementId=joined.Elements[1].Id,Width=8,Depth=3,Length=16,LocalAxial=0});var joinedSolid=CadModelService.Build(joined);
            var continuous=new Part{DocumentType="shaft",Bore=0,Keyway=false,Elements=[new AxialElement{Diameter=40,Length=60}]};continuous.ShaftKeyways.Add(new ShaftKeyway{ElementId=continuous.Elements[0].Id,Width=8,Depth=3,Length=16,LocalAxial=30});
            Require(Math.Abs(joinedSolid.Stats.Volume-CadModelService.Build(continuous).Stats.Volume)<.001,"Motor integrado: chavetero en unión equivale al mismo chavetero en tramo continuo");
            joined.ShaftKeyways.Add(new ShaftKeyway{ElementId=joined.Elements[1].Id,Width=8,Depth=3,Length=16,LocalAxial=0,Angle=360});bool duplicateRejected=false;try{GeometryCode.Validate(joined);}catch(InvalidDataException){duplicateRejected=true;}Require(duplicateRejected,"Duplicado de chavetero rechazado por el EXE final");
            Require(model.Views.Count==3&&model.Views.Values.All(v=>v.Visible.Length>0),"Tres vistas ortográficas derivadas del mismo sólido CAD");
            Require(model.Stats.Operations.Contains("Planificado longitudinal"),"Planificado real integrado en el motor del EXE");
            Require(model.ThreadVisible.Length>0&&model.ThreadCurves.Length>0&&model.Stats.ThreadSymbolCount>0,"Rosca marcada en isométrica y modelo 3D");
            string surfaceCode=GeometryCode.Encode(shaft);Require(surfaceCode.StartsWith("CEP3-")&&GeometryCode.Encode(GeometryCode.Decode(surfaceCode))==surfaceCode,"Rosca izquierda y planificado reconstruidos por código");
            shaft.ExtraHoles.Add(new ExtraHole{ElementId=shaft.Elements[1].Id,Direction=MachiningGeometry.LateralEntry,Kind="Ciego",Size="6",LocalAxial=40,Angle=90,Depth=8,Radius=0});
            Require(CadModelService.Build(shaft).Stats.Valid,"Taladro lateral real desde la superficie planificada en el motor integrado");
            surfaceCode=GeometryCode.Encode(shaft);Require(surfaceCode.StartsWith("CEP4-")&&GeometryCode.Encode(GeometryCode.Decode(surfaceCode))==surfaceCode,"CEP4 conserva taladro lateral y sentido de rosca");
            var centred=new Part{DocumentType="shaft",Bore=0,Keyway=false};var end=new AxialElement{Diameter=35,Length=40};centred.Elements.Add(end);centred.ExtraHoles.Add(new ExtraHole{ElementId=end.Id,Kind="Rosca",Size="8",Radius=0,Depth=12});Require(CadModelService.Build(centred).Stats.Valid,"Rosca M8 centrada real en eje macizo");
            centred.ExtraHoles[0].ThreadPitch=1;centred.ExtraHoles[0].ThreadKind="Paso fino";centred.ExtraHoles[0].ThreadLength=8;centred.ExtraHoles[0].ThreadLeftHand=true;centred.Edges.Add(new EdgeTreatment{ElementId=end.Id,Size=1});centred.Edges.Add(new EdgeTreatment{ElementId=end.Id,Side="Derecha",Kind="Radio",Size=1});centred.Grooves.Add(new RetainingGroove{ElementId=end.Id,LocalAxial=24,Width=1.5,Depth=1});Require(CadModelService.Build(centred).Stats.Operations.Any(x=>x.Contains("Ranura circlip")),"Acabados reales y ranura disponibles dentro del motor integrado");string finishCode=GeometryCode.Encode(centred);Require(finishCode.StartsWith("CEP5-")&&GeometryCode.Encode(GeometryCode.Decode(finishCode))==finishCode,"CEP5 reconstruye bordes, ranuras y rosca interior izquierda");var recovery=new DraftRecovery(root);recovery.Write(centred);Require(GeometryCode.Encode(recovery.Read()!)==finishCode,"Copia de recuperación mantiene el modelo completo");recovery.Clear();
            var annotations=new PrintAnnotationPlan(centred);Require(annotations.Diameters.Count(d=>!d.Interior)==centred.Elements.Count(e=>!e.FlatEnabled)&&annotations.Diameters.Where(d=>!d.Interior).All(d=>d.View=="side"),"Cada escalón con su diámetro en la vista longitudinal (semicorte)");Require(annotations.Positions.Single(p=>p.Source=="groove").Text=="24"&&PrintAnnotationPlan.HoleView(centred,centred.ExtraHoles[0])=="left","Cota de posición de circlip y rosca identificada en su frontal");
            PdfExportService.Export(shaft,Path.Combine(root,"plano-eje.pdf"));Require(new FileInfo(Path.Combine(root,"plano-eje.pdf")).Length>10000,"PDF completo generado por el EXE aislado");
            Require(!System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(root,"plano-eje.pdf"))).Contains("/Subtype /Image")&&PdfExportService.LastAudit.All(a=>a.Errors.Count==0),"PDF vectorial sin imágenes y anotaciones verificadas");
            var gear=new Part{Code="P-0001",Bore=25};var body=new AxialElement{Diameter=45,Length=20};gear.Elements.Add(body);gear.Elements.Add(new AxialElement{Type="crown",Family="chain",ChainCode="08B-1",Teeth=19,Pitch=12.7,RollerDiameter=8.51,Width=7.2});gear.Elements.Add(new AxialElement{Diameter=45,Length=10});
            gear.SetScrews.Add(new SetScrew{ElementId=body.Id,Thread="M6",LocalAxial=10});
            var gearModel=CadModelService.Build(gear);Require(gearModel.Stats.Valid,"CAD real del piñón conservado");
            var side=gearModel.Views["side"];Require(side.ToothAxialEdges.Length>0&&SideHiddenContours.Filter(gear,side).Length<side.Hidden.Length,"Dentado oculto simplificado en lateral desde el CAD integrado");
            var storage=new DataStorageService(Path.Combine(root,"settings.json"),Path.Combine(root,"datos"),Path.Combine(root,"legacy-absent.json"));storage.Initialize();storage.Store().Upsert(shaft);storage.Store().Upsert(gear);
            window=new MainWindow(storage.Store()){Width=1920,Height=1040};
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            typeof(MainWindow).GetField("storage",flags)!.SetValue(window,storage);
            window.Show();Capture(window,Path.Combine(root,"inicio.png"));
            Require(window.DataFolderPath==storage.Paths.Root,"Botón de carpeta usa la ruta configurada y no la del EXE");
            typeof(MainWindow).GetMethod("Catalog_Click",flags)!.Invoke(window,new object[]{window,new RoutedEventArgs()});
            var filter=(ComboBox)window.FindName("CatalogTypeFilter");var list=(ListBox)window.FindName("CatalogList");
            Require(list.Items.Count==2,"Catálogo conjunto de ejes y piñones");filter.SelectedIndex=1;Require(list.Items.Count==1&&((Part)list.Items[0]).DocumentType=="sprocket","Filtro piñones funciona");filter.SelectedIndex=2;Require(list.Items.Count==1&&((Part)list.Items[0]).DocumentType=="shaft","Filtro ejes funciona");filter.SelectedIndex=0;
            Capture(window,Path.Combine(root,"catalogo.png"));filter.IsDropDownOpen=true;window.UpdateLayout();
            window.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Render);
            var popup=(Popup)filter.Template.FindName("PART_Popup",filter);Capture((FrameworkElement)popup.Child,Path.Combine(root,"filtro.png"));filter.IsDropDownOpen=false;
            var restart=new DataStorageService(Path.Combine(root,"settings.json"),Path.Combine(root,"unused"),Path.Combine(root,"legacy-absent.json"));restart.Initialize();Require(restart.Store().Load().Count==2,"Datos persistentes independientes del EXE");
            log.Add($"Versión {AppVersion.Current} verificada.");File.WriteAllLines(Path.Combine(root,"resultado.txt"),log);return 0;
        }
        catch(Exception ex){log.Add(ex.ToString());File.WriteAllLines(Path.Combine(root,"resultado.txt"),log);return 1;}
        finally
        {
            window?.Close();string? cache=CadRuntimeService.VerificationCacheRoot;CadRuntimeService.VerificationCacheRoot=null;
            // El motor extraído para la prueba ocupa unos 670 MB: no se deja en la carpeta temporal.
            for(int i=0;i<5&&cache is not null&&Directory.Exists(cache);i++)try{Directory.Delete(cache,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Thread.Sleep(500);}
        }
    }
    static void Capture(FrameworkElement element,string file)
    {
        element.UpdateLayout();element.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.Render);
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(element);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(file);png.Save(stream);
    }

    /// <summary>Giro relativo y viaje de conjuntos en un paquete .cecatalogo, con piezas renumeradas al llegar.</summary>
    static void CheckMotionAndTransfer(string root,string sample,Action<bool,string> Require)
    {
        Part Pin(string code,params (string Family,int Teeth)[] crowns){var p=new Part{Code=code,Bore=12,Keyway=false};foreach(var c in crowns)p.Elements.Add(new AxialElement{Type="crown",Family=c.Family,Teeth=c.Teeth,Module=2,Width=7.2});return p;}
        var a=Pin("P-0001",("chain",20));var b=Pin("P-0002",("chain",40),("chain",15));var c=Pin("P-0003",("chain",30),("gear",20));var d=Pin("P-0004",("gear",30));
        AssemblyNode At(Part p,double x,double y)=>new(){PartId=p.DocumentId,PartCode=p.Code,X=x,Y=y};ChainStop Stop(AssemblyNode n,Part p,int i)=>new(){NodeId=n.Id,CrownId=p.Elements[i].Id};
        var na=At(a,0,0);var nb=At(b,300,0);var nc=At(c,700,0);var nd=At(d,750,0);var idle=new AssemblyNode{Kind="idler",Diameter=80,X=150,Y=70};var doc=new SprocketAssembly{Name="Giro",Nodes=[na,nb,nc,nd,idle],Drive=new(){NodeId=na.Id}};
        doc.Chains.Add(new(){Name="C1",Stops=[Stop(na,a,0),Stop(nb,b,0),new(){NodeId=idle.Id,Side="in"}]});doc.Chains.Add(new(){Name="C2",Stops=[Stop(nb,b,1),Stop(nc,c,0)]});
        Part? Res(AssemblyNode n)=>new[]{a,b,c,d}.FirstOrDefault(p=>p.DocumentId==n.PartId);var m=AssemblyMotion.Solve(doc,Res)!;
        Require(m.Nodes[nb.Id] is { Fraction:"1/2",Clockwise:true }&&m.Nodes[nc.Id] is { Fraction:"1/4",Clockwise:true }&&m.Nodes[nd.Id] is { Fraction:"1/6",Clockwise:false }&&!m.Nodes[idle.Id].Clockwise&&!m.Nodes[idle.Id].Exact&&m.Problems.Count==0,"Giro: fracciones por cadena, piñón doble y engrane, con el tensor al revés");
        doc.Chains.Add(new(){Name="C3",Stops=[Stop(na,a,0),Stop(nc,c,0)]});Require(AssemblyMotion.Solve(doc,Res)!.Problems.Count==1,"Giro: avisa de un bucle de cadenas que se bloquearía");doc.Chains.RemoveAt(2);

        string folder=Path.Combine(root,"prueba-conjuntos-paquete"),file=Path.Combine(folder,"conjuntos.cecatalogo");Directory.CreateDirectory(folder);
        var source=new DataStorageService(Path.Combine(folder,"s.json"),Path.Combine(folder,"a"),Path.Combine(folder,"no.json"));source.Initialize();source.Store().Save([a,b,c,d]);
        var front=AssemblyGeometry.Layers(c,false);var back=AssemblyGeometry.Layers(c,true);nc.Flipped=true;
        Require(front[^1].Hidden&&front[^1].Diameter<front[0].Diameter&&!back.Any(l=>l.Hidden)&&back[^1].Teeth==20&&AssemblyStore.Serialize(doc).Split("\"Flipped\"").Length==2&&AssemblyGeometry.Describe(c,true).StartsWith("Delante M2 Z20 · detrás"),"Conjunto: dar la vuelta a un piñón cambia qué corona queda delante");
        Require(AssemblyMotion.Solve(doc,Res)!.Nodes[nd.Id].Fraction=="1/6","Conjunto: dar la vuelta no altera cadenas, engrane ni velocidades");
        doc.Photo=new AssemblyPhoto{Path=source.Photos.Import(sample),Width=200};new AssemblyStore(source.Paths.Catalog).Upsert(doc);var sent=new AssemblyStore(source.Paths.Catalog).Load()[0];
        CatalogTransfer.Export(file,source.Store().Snapshot(),source.Store().Load(),source.Photos,[sent]);var pack=CatalogTransfer.Read(file);
        Require(pack.Catalog.Assemblies?.Count==1&&AssemblyTransfer.Content(pack.Catalog.Assemblies[0])==AssemblyTransfer.Content(sent),"Paquete: el conjunto viaja completo, con su foto y su tracción");
        var target=new DataStorageService(Path.Combine(folder,"t.json"),Path.Combine(folder,"b"),Path.Combine(folder,"no.json"));target.Initialize();var store=target.Store();var sets=new AssemblyStore(target.Paths.Catalog);
        var mine=Pin("P-0002",("chain",25));store.Save([mine]);sets.Upsert(new SprocketAssembly{Name="Mío",Nodes=[At(mine,0,0)]});
        var plan=new CatalogImportPlan(store.Snapshot(),pack,sets.Load());bool asks=plan.Rows[1].Choice is null&&plan.AssemblyRows[0].Choice is null;plan.Rows[1].Choice=ImportChoice.KeepBoth;plan.AssemblyRows[0].Choice=ImportChoice.KeepBoth;
        CatalogTransfer.Apply(store,target.Photos,plan,sets,target.Paths.Backups,out var done);var got=sets.Load();var arrived=got.SingleOrDefault(x=>x.Name=="Giro");var parts=store.Load();
        Require(asks&&done.Added==1&&got.Count==2&&arrived?.Code=="C-0002"&&arrived.Nodes.Where(n=>n.Kind=="part").All(n=>parts.Any(p=>p.DocumentId==n.PartId&&p.Code==n.PartCode))&&arrived.Nodes[1].PartCode=="P-0005"&&File.Exists(target.Photos.Resolve(arrived.Photo!.Path)),"Paquete: con códigos repetidos, el conjunto sigue a sus piezas renumeradas");
        Require(AssemblyMotion.Solve(arrived!,n=>parts.FirstOrDefault(p=>p.DocumentId==n.PartId))!.Nodes[arrived!.Nodes[3].Id].Fraction=="1/6","Paquete: el giro sigue saliendo igual después de importar");
        plan=new CatalogImportPlan(store.Snapshot(),pack,sets.Load());plan.Rows[1].Choice=ImportChoice.Replace;plan.AssemblyRows[0].Choice=ImportChoice.KeepLocal;CatalogTransfer.Apply(store,target.Photos,plan,sets,target.Paths.Backups,out _);
        Require(sets.Load().Single(x=>x.Name=="Mío").Nodes[0].PartId==b.DocumentId,"Paquete: al sustituir una pieza, los conjuntos de aquí pasan a la nueva");
    }
}
