#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Hardware.Usb;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using EdiabasLib;

namespace BmwDeepObd
{
    public partial class BavarianVehicleActivity
    {
        // Callers retain transport lock, identity checks, file hashes, job allowlists and result validation.
        private EdInterfaceObd CreateTransport(EdiabasNet ed,UsbManager manager,BavarianEndpoint endpoint)
        {
            var transport=new EdInterfaceObd();ed.EdInterfaceClass=transport;BavarianConnection.Configure(this,manager,endpoint,transport);return transport;
        }
        private static void ExecutePreparedJob(EdiabasNet ed,string job,string argument,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();ed.ArgString=argument;ed.ArgBinaryStd=null;ed.ResultsRequests=string.Empty;ed.ExecuteJob(job);
        }
        private sealed class RequestResult
        {
            public string Text,Identity,Variant;
            public List<Dictionary<string,string>> FaultRows;
            public Dictionary<int,List<Dictionary<string,string>>> ExtraDetails=new Dictionary<int,List<Dictionary<string,string>>>();
            public string Vin,ExtraNote,VehicleOrder;
            public BavarianVehicleOrder.DecodedOrder DecodedFa;
            public double? EngineRpm;
            public int Ok,Failed;
        }
        private static string Describe(Exception ex)
        {
            if(ex is System.OperationCanceledException)return "Request cancelled";
            if(ex is EdiabasNet.EdiabasNetException ee)return "EDIABAS "+ee.ErrorCode+" — "+EdiabasNet.GetErrorDescription(ee.ErrorCode);
            if(ex is IOException || ex is InvalidOperationException)return ex.GetType().Name+": "+ex.Message;
            return BavarianLanguage.Error("Diagnostic request failed",ex);
        }
        private void VerifyFile(string name,string expectedHash)
        {
            using var stream=File.OpenRead(Path.Combine(Root,name));
            if(!string.Equals(Convert.ToHexString(SHA256.HashData(stream)),expectedHash,StringComparison.OrdinalIgnoreCase))
                throw new IOException("ECU file hash mismatch: "+name);
        }
        private RequestResult Execute(UsbManager manager,string deviceName,string name,string[] jobs,string expected,string expectedVariant,CancellationToken token,bool live,IProgress<BavarianLiveFrame> progress,string csvPath,bool readDetails=false,bool readVin=false,bool readFa=false)
        {
            if(!TransportLock.Wait(0))throw new InvalidOperationException("Transport busy");
            try
            {
                token.ThrowIfCancellationRequested();
                var current=GetDevice(manager);
                if(current==null||current.DeviceName!=deviceName||!Ready(manager,current))throw new IOException("Adapter changed");
                bool groupMode=Groups.TryGetValue(name,out string groupHash);
                if(!groupMode)groupMode=BavarianScanCatalog.TryGroupHash(name,out groupHash);
                VerifyFile(name,groupMode?groupHash:Approved[name]);
                if(groupMode)VerifyFile("t_grtb.prg","7b564434408d5256606d26b0f57b50739b7e029ef3cef967748a08eb05717791");
                using var ediabas=new EdiabasNet();
                ediabas.SetConfigProperty("EcuPath",Root);
                if(!groupMode)ediabas.SgbdFileName=name;
                ediabas.AbortJobFunc=()=>token.IsCancellationRequested;
                var transport=CreateTransport(ediabas,manager,current);
                using var registration=token.Register(()=>transport.TransmitCancel(true));
                string variant=name;
                if(groupMode)
                {
                    var timer=Stopwatch.StartNew();
                    try
                    {
                        ediabas.ResolveSgbdFile(name);
                        token.ThrowIfCancellationRequested();
                        variant=ediabas.SgbdFileName?.ToLowerInvariant()??"";
                        if(!VariantMatches(name,variant))throw new IOException("Detected variant is not approved: "+variant);
                        string variantHash=BavarianScanCatalog.IsExtended(name)&&BavarianScanCatalog.TryVariantHash(name,variant,out string scanHash)?scanHash:Approved[variant];
                        VerifyFile(variant,variantHash);
                        BavarianConnection.Log(this,"ECU resolved: "+variant);Log("RESOLVE "+name+" -> "+variant+" "+timer.ElapsedMilliseconds+" ms");
                    }
                    catch(Exception ex){BavarianConnection.Log(this,"Resolve failed: "+ex.GetType().Name);Log("RESOLVE FAIL "+name+" "+timer.ElapsedMilliseconds+" ms "+Describe(ex));throw;}
                }
                if(expectedVariant!=null&&expectedVariant!=variant)throw new IOException("ECU variant changed; reconnect.");
                var lines=new List<string>{"ECU: "+variant};
                var result=new RequestResult{Variant=variant};
                using var csv=live?new StreamWriter(csvPath,false,new UTF8Encoding(false)):null;
                if(csv!=null){csv.WriteLine(BavarianLiveFrame.CsvHeader);csv.Flush();}
                var liveTimer=Stopwatch.StartNew();
                string[] cycleJobs=expected!=null?new[]{"IDENT"}.Concat(jobs).ToArray():jobs;
                bool firstCycle=true;
                int injectorReads=0;
                do
                {
                var frame=new BavarianLiveFrame(false,variant);
                foreach(string job in firstCycle?cycleJobs:jobs)
                {
                    token.ThrowIfCancellationRequested();
                    bool allowedExtra=ExtraFor(variant,job);
                    bool clear=!current.Bluetooth&&job=="CLEAR_CONFIRMED"&&expected!=null&&expectedVariant==variant&&((name=="d_motor.grp"&&variant=="d50m57e0.prg")||(name=="d_egs.grp"&&variant=="gs19a.prg"))&&!live;
                    if(job!="IDENT"&&job!="FS_LESEN"&&!EngineJobs.Contains(job)&&!GearboxJobs.Contains(job)&&!allowedExtra&&!clear&&!(variant=="gs19a.prg"&&!live&&expected!=null&&AdaptationJobs.Contains(job)))throw new InvalidOperationException("Job blocked");
                    var sw=Stopwatch.StartNew();
                    var jobLines=new List<string>();
                    try
                    {
                    ExecutePreparedJob(ediabas,clear?"FS_LOESCHEN":job,clear&&variant=="d50m57e0.prg"?"0xFFFF":string.Empty,token);
                    var rows=ediabas.ResultSets;
                    if(rows==null||rows.Count<2)throw new IOException("No ECU results");
                    var data=rows.Skip(1).ToArray();
                    var statuses=data.Where(r=>r.ContainsKey("JOB_STATUS")).Select(r=>Convert.ToString(r["JOB_STATUS"].OpData,CultureInfo.InvariantCulture)).ToArray();
                    if(((clear||AdaptationJobs.Contains(job))&&statuses.Length==0)||statuses.Any(s=>!string.Equals(s,"OKAY",StringComparison.OrdinalIgnoreCase)))throw new IOException("ECU reported unsuccessful job");
                    if(job=="IDENT"&&!data.Any(r=>r.Keys.Any(k=>k!="JOB_STATUS")))throw new IOException("No identification data");
                    jobLines.Add(job);
                    foreach(var row in data)
                        foreach(var kv in row)
                        {
                            if(kv.Key=="JOB_STATUS")continue;
                            string value=kv.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(kv.Value.OpData,CultureInfo.InvariantCulture);
                            jobLines.Add(kv.Key+": "+value);
                        }
                    if(job=="IDENT")
                    {
                        result.Identity=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",jobLines.Skip(1).OrderBy(x=>x,StringComparer.Ordinal)))));
                        if(expected!=null&&expected!=result.Identity)throw new IOException("ECU identification changed; reconnect.");
                    }
                    token.ThrowIfCancellationRequested();
                    if(!live&&variant=="d50m57e0.prg"&&job=="STATUS_MOTORDREHZAHL")
                    {
                        var values=data.Where(r=>r.ContainsKey("STAT_MOTORDREHZAHL_WERT")&&r.ContainsKey("STAT_MOTORDREHZAHL_EINH")).ToArray();
                        if(values.Length==1&&Convert.ToString(values[0]["STAT_MOTORDREHZAHL_EINH"].OpData,CultureInfo.InvariantCulture)=="rpm"&&double.TryParse(Convert.ToString(values[0]["STAT_MOTORDREHZAHL_WERT"].OpData,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out double rpm)&&double.IsFinite(rpm)&&rpm>=0)result.EngineRpm=rpm;
                    }
                    string report=string.Join("\n",jobLines);
                    if(live&&job!="IDENT")
                    {
                        if(job==BavarianLiveFrame.InjectorJob)
                        {
                            injectorReads++;
                            if(injectorReads<=8||injectorReads%50==0&&injectorReads<=300)
                                Log("INJECTOR RAW "+variant+" sample="+injectorReads+"\n"+report);
                        }
                        var numericRows=data.Select(row=>row.ToDictionary(k=>k.Key,k=>Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                        var samples=BavarianLiveFrame.ParseSamples(job,variant,numericRows,sw.ElapsedMilliseconds,allowedExtra);
                        foreach(var sample in samples)
                        {
                            frame.Samples.Add(sample);csv.WriteLine(sample.ToCsv(false,variant));
                        }
                        csv.Flush();
                        if(firstCycle&&allowedExtra&&job!=BavarianLiveFrame.InjectorJob)Log("EXPERIMENTAL "+job+"\n"+report);
                        if(job==BavarianLiveFrame.InjectorJob&&_injectors&&(injectorReads==1||injectorReads==50))
                        {
                            // Documented read-only companion job. Never start or stop ECU measurement modes.
                            try
                            {
                                token.ThrowIfCancellationRequested();
                                ExecutePreparedJob(ediabas,"STATUS_LAUFUNRUHE_DREHZAHL",string.Empty,token);
                                token.ThrowIfCancellationRequested();
                                var probe=ediabas.ResultSets;
                                if(probe!=null&&probe.Count>=2)Log("INJECTOR SPEED RAW "+variant+"\n"+string.Join("\n",probe.Skip(1).SelectMany(row=>row.Select(k=>k.Key+": "+(k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))))));
                                else Log("INJECTOR SPEED RAW unavailable");
                            }
                            catch(Exception ex){if(token.IsCancellationRequested)throw;Log("INJECTOR SPEED RAW unavailable: "+Describe(ex));}
                        }
                    }
                    else
                    {
                        if(job=="FS_LESEN")
                            result.FaultRows=data.Select(row=>row.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                        if(job=="FS_LESEN"&&AutoMode)lines.Clear();
                        if(job=="FS_LESEN"&&AutoMode)
                            lines.Add(BavarianLiveFrame.FormatFaults(data.Select(row=>row.ToDictionary(k=>k.Key,k=>Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))),_ru));
                        else if(!AutoMode||job=="IDENT"||!EngineJobs.Contains(job)&&!GearboxJobs.Contains(job))
                            lines.Add(report+"\nResponse: "+sw.ElapsedMilliseconds+" ms\n");
                        else
                            lines.Add(BavarianLiveFrame.FormatStatus(job,data.Select(row=>row.ToDictionary(k=>k.Key,k=>Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))),_ru));
                        Log("OK "+job+" "+sw.ElapsedMilliseconds+" ms\n"+report);
                    }
                    result.Ok++;
                    }
                    catch(Exception ex)
                    {
                        Log("FAIL "+job+" "+sw.ElapsedMilliseconds+" ms "+Describe(ex));
                        if(live||job=="IDENT"||clear||jobs.Length<=2||token.IsCancellationRequested)throw;
                        // Preserve successful readings; stop on transport errors.
                        if(ex is EdiabasNet.EdiabasNetException || ex is IOException)throw;
                        result.Failed++;
                        lines.Add(job+": "+Describe(ex));
                    }
                }
                if(live)
                {
                    frame.ElapsedSeconds=liveTimer.Elapsed.TotalSeconds;
                    progress?.Report(frame);
                    if(firstCycle)Log("LIVE first cycle OK "+variant);
                    firstCycle=false;
                    if(token.WaitHandle.WaitOne(200))break;
                }
                }while(live&&!token.IsCancellationRequested);
                if(!live&&(result.FaultRows!=null||readVin||readFa))
                {
                    try
                    {
                        List<Dictionary<string,string>> ReadAdditional(string job,string arg)
                        {
                            token.ThrowIfCancellationRequested();
                            ExecutePreparedJob(ediabas,job,arg,token);
                            token.ThrowIfCancellationRequested();
                            var r=ediabas.ResultSets;
                            if(r==null||r.Count<2)throw new IOException("No additional ECU results");
                            var rows=r.Skip(1).Select(row=>row.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                            if(rows.Any(row=>row.TryGetValue("JOB_STATUS",out string status)&&!string.Equals(status,"OKAY",StringComparison.OrdinalIgnoreCase)))throw new IOException("Additional job unsuccessful");
                            return rows;
                        }
                        if(readVin&&name=="d_cas.grp"&&variant=="cas.prg")
                        {
                            var vins=ReadAdditional("STATUS_FAHRGESTELLNUMMER","").Where(row=>row.ContainsKey("FGNUMMER")).Select(row=>row["FGNUMMER"]?.Trim()).Distinct().ToArray();
                            if(vins.Length!=1||vins[0]==null||!System.Text.RegularExpressions.Regex.IsMatch(vins[0],@"^[A-HJ-NPR-Z0-9]{17}$"))throw new IOException("VIN absent or invalid");
                            result.Vin=vins[0];Log("OK CAS VIN (not logged)");
                        }
                        if(readFa&&name=="d_cas.grp"&&variant=="cas.prg"&&result.Vin!=null)
                        {
                            var fa=ReadAdditional("C_FA_LESEN","");
                            var status=fa.Where(r=>r.ContainsKey("JOB_STATUS")).Select(r=>r["JOB_STATUS"]).ToArray();
                            var order=fa.Where(r=>r.ContainsKey("FAHRZEUGAUFTRAG")).Select(r=>r["FAHRZEUGAUFTRAG"]).Distinct().ToArray();
                            if(status.Length==0||status.Any(x=>x!="OKAY")||!fa.Any(r=>r.TryGetValue("SPEICHER_STATUS",out var occupied)&&occupied=="BELEGT")||order.Length!=1||string.IsNullOrWhiteSpace(order[0]))throw new IOException("FA unavailable or not occupied");
                            result.VehicleOrder=order[0];
                            var stream=BavarianVehicleOrder.HexStream(order[0]);
                            if(stream!=null)
                            {
                                // No vehicle interface is installed in this separate interpreter.
                                VerifyFile("fa.prg","154cd248a04b0d0661b528a7150d6c22214094937628678dab371511302500ed");
                                using var decoder=new EdiabasNet();
                                decoder.SetConfigProperty("EcuPath",Root);
                                decoder.SgbdFileName="fa.prg";
                                decoder.AbortJobFunc=()=>token.IsCancellationRequested;
                                decoder.ArgBinary=stream;decoder.ArgBinaryStd=null;decoder.ResultsRequests=string.Empty;
                                decoder.ExecuteJob("FA_STREAM2STRUCT");
                                var decoded=decoder.ResultSets;
                                if(decoded==null||decoded.Count<2)throw new IOException("FA decoder returned no result");
                                var decodedRows=decoded.Skip(1).Select(row=>row.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                                result.DecodedFa=BavarianVehicleOrder.ParseDecoded(decodedRows);
                                if(result.DecodedFa==null)throw new IOException("FA decoder result did not pass validation");
                            }
                        }
                        if(readDetails&&result.FaultRows!=null&&(variant=="d50m57e0.prg"||variant=="gs19a.prg"))
                        {
                            var codes=BavarianFaultPanel.ParseRecords(result.FaultRows).Where(r=>BavarianFaultRecords.State(r)=="33"||BavarianFaultRecords.State(r)=="35")
                                .Select(r=>r.TryGetValue("F_ORT_NR",out string raw)&&int.TryParse(raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out int code)&&code>0&&code<=65535?code:0)
                                .Where(code=>code>0).Distinct().ToArray();
                            foreach(int code in codes.Take(6))
                            {
                                var detailRows=ReadAdditional("FS_LESEN_DETAIL",code.ToString(CultureInfo.InvariantCulture));
                                var match=BavarianFaultPanel.ParseRecords(detailRows).Where(r=>r.TryGetValue("F_ORT_NR",out string value)&&int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)&&n==code).ToList();
                                if(match.Count!=1)throw new IOException("Detail response did not match requested code "+code.ToString("X4"));
                                result.ExtraDetails[code]=match;
                                Log("OK FS_LESEN_DETAIL "+code.ToString("X4")+"\n"+string.Join("\n",match[0].Select(k=>k.Key+": "+k.Value)));
                            }
                            if(codes.Length>6)result.ExtraNote="Details limited to first six confirmed records.";
                        }
                    }
                    catch(Exception ex)
                    {
                        result.ExtraNote="Additional read incomplete: "+Describe(ex);
                        Log("EXTRA READ FAIL "+Describe(ex));
                    }
                }
                if(live)Log("LIVE ended "+variant+" jobs="+result.Ok);
                result.Text=live?"Recorded jobs: "+result.Ok:string.Join("\n",lines);
                return result;
            }
            finally{TransportLock.Release();}
        }
    }
}
#endif
