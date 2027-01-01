using System.Text;
using System.Security.Cryptography;

namespace AdsKill.Windows;

// Manual shared case based on the verified archive. No provider login,
// navigation, transfer or send is performed here. The owner chooses each
// evidence range, attributed reply and handoff, and pastes manually.
internal static class NexusSharedAuditDialog
{
    private sealed record RangeRow(NexusRepositoryAuditLedger.Segment Range) {
        public override string ToString()=>Range.Path+" · segmento "+Range.Id+" · byte "+Range.Offset+"+"+Range.Bytes;
    }
    private sealed record TurnRow(NexusRepositoryAuditCase.Turn Turn) {
        public override string ToString()=>"#"+Turn.Number+" · "+Turn.Recipient+" · "+
            (Turn.OwnerAttributedReply is not null?"risposta attribuita":Turn.OwnerSubmitted?"invio dichiarato":"preparato localmente");
    }
    private static Label Line(string text)=>new(){Text=text,AutoSize=true,UseMnemonic=false,MaximumSize=new(650,0),Margin=new(3,8,3,3)};
    private static Button Button(string text)=>new(){Text=text,AutoSize=true};
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,MaximumSize=new(660,0)};
        row.Controls.AddRange(controls);return row;
    }
    private static TextBox Box(string label,int length,int height=0)=>new(){Width=650,Height=height>0?height:26,
        Multiline=height>0,ScrollBars=height>0?ScrollBars.Both:ScrollBars.None,MaxLength=length,
        AccessibleName=label,PlaceholderText=label,WordWrap=true};
    private static ListBox List(string name,int height,bool multi=false)=>new(){Width=650,Height=height,HorizontalScrollbar=true,
        IntegralHeight=false,AccessibleName=name,SelectionMode=multi?SelectionMode.MultiExtended:SelectionMode.One};
    private static bool Confirm(Form form,string text)=>MessageBox.Show(form,text,"AIVEXUS Nexus",
        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;

    internal static Form? Create(NexusSharedAuditSession session,Func<bool> ownerAlive) {
        if(!ownerAlive()||!session.TryOpen()){session.Revoke();return null;}
        var archive=session.Archive;
        bool Authority()=>ownerAlive()&&session.Current();
        var form=new Form{Text="Nexus · caso condiviso Gemini / Gru",Width=735,Height=870,
            MinimumSize=new(700,500),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new(12)};
        form.Controls.Add(panel);
        panel.Controls.Add(Line(archive.Snapshot.Repository+" · commit "+archive.Snapshot.Commit+"\nTree "+archive.Snapshot.TreeSha+
            "\nAmbito locale: "+archive.SelectedCount+"/"+archive.Entries.Count+" file verificati nello ZIP. "+
            "Gemini e Gru sono etichette attribuite da te, non identità collegate. Nessun caricamento, invio o lettura esterna automatica."));
        var question=Box("Domanda comune di audit",2001,62);panel.Controls.Add(question);
        var start=Button("Apri caso con domanda comune");var restore=Button("Riprendi caso JSON locale");
        var save=Button("Salva caso JSON locale");panel.Controls.Add(Row(start,restore,save));
        var coverage=Line("Nessun caso aperto.");coverage.AccessibleName="Copertura locale audit";
        panel.Controls.Add(coverage);
        panel.Controls.Add(Line("1. Cerca un file, seleziona i segmenti pertinenti. Aggiungi al lotto fino a 6 intervalli. Non serve caricare tutti i lotti in ordine."));
        var filter=Box("Cerca percorso del file",400);
        var results=List("Segmenti verificati trovati",100,true);panel.Controls.Add(filter);panel.Controls.Add(results);
        var viewRange=Button("Leggi segmento");var add=Button("Aggiungi segmenti al lotto");panel.Controls.Add(Row(viewRange,add));
        var basket=List("Segmenti del lotto",72,true);panel.Controls.Add(basket);
        var remove=Button("Rimuovi selezionati");var clear=Button("Svuota lotto");panel.Controls.Add(Row(remove,clear));
        panel.Controls.Add(Line("2. Scegli destinatario e, facoltativamente, risposte precedenti da inoltrare come testo non verificato."));
        var recipient=new ComboBox{Width=200,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Destinatario attribuito"};
        recipient.Items.AddRange(Enum.GetValues<NexusRepositoryAuditCase.Reviewer>().Cast<object>().ToArray());
        panel.Controls.Add(recipient);
        var refs=List("Risposte da includere esplicitamente",72,true);panel.Controls.Add(refs);
        var prepare=Button("Prepara anteprima esatta");panel.Controls.Add(prepare);
        var preview=Box("Anteprima lotto condiviso",int.MaxValue,125);preview.ReadOnly=true;panel.Controls.Add(preview);
        var copy=Button("Copia lotto");var export=Button("Esporta lotto TXT locale");panel.Controls.Add(Row(copy,export));
        panel.Controls.Add(Line("3. Trasferisci tu il lotto nella scheda o finestra ufficiale del revisore. "+
            "Puoi passare alle schede ADS Kill senza chiudere il caso; sposta o riduci questa finestra e riaprila con Nexus. "+
            "Gemini nel browser di sistema resta un percorso provvisorio. "+
            "Scegli il lotto nella cronologia e dichiara il trasferimento. La dichiarazione non dimostra lettura."));
        var gemini=Button("Apri Gemini nel browser di sistema");panel.Controls.Add(Row(gemini));
        var history=List("Cronologia lotti e risposte",105);panel.Controls.Add(history);
        var submitted=Button("Dichiaro lotto trasferito");var readReply=Button("Leggi risposta attribuita");panel.Controls.Add(Row(submitted,readReply));
        var response=Box("Incolla qui risposta del destinatario selezionato (max 8192 byte)",8193,100);panel.Controls.Add(response);
        var import=Button("Importa risposta attribuita");panel.Controls.Add(import);
        panel.Controls.Add(Line("4. Verifica una citazione esatta presente nella risposta: scegli il segmento del lotto e incolla il testo citato. "+
            "Una corrispondenza locale non dimostra lettura integrale da parte del modello."));
        var quoteRange=new ComboBox{Width=650,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Segmento citato del lotto"};panel.Controls.Add(quoteRange);
        var quote=Box("Citazione esatta (almeno 16 byte o segmento più corto intero)",513,58);panel.Controls.Add(quote);
        var verify=Button("Verifica citazione locale");panel.Controls.Add(verify);
        var status=Line("");status.AccessibleName="Esito caso condiviso";panel.Controls.Add(status);
        var close=Button("Chiudi");close.Click+=(_,_)=>form.Close();form.CancelButton=close;panel.Controls.Add(close);
        NexusRepositoryAuditCase? audit=null;NexusRepositoryAuditCase.Preview? prepared=null;
        var cancellation=new CancellationTokenSource();
        var monitor=new System.Windows.Forms.Timer{Interval=200};
        var token=cancellation.Token;bool busy=false,updating=false,dirty=false;
        Form? detailWindow=null;
        Task<NexusRepositoryAuditCase?>? openWorker=null;
        var chosen=new SortedDictionary<int,NexusRepositoryAuditLedger.Segment>();
        bool Visible()=>!form.IsDisposed&&!form.Disposing&&form.Visible&&!token.IsCancellationRequested;
        void RevokeDisplay() {
            monitor.Stop();session.Revoke();
            audit?.Revoke();audit=null;prepared=null;chosen.Clear();dirty=false;
            if(detailWindow is {IsDisposed:false} detail)detail.Close();
            question.Clear();filter.Clear();preview.Clear();response.Clear();quote.Clear();
            busy=false;status.Text="Caso non più autorizzato. Chiudi e verifica nuovamente lo ZIP.";
            Refresh();
            try {cancellation.Cancel();}catch(AggregateException){}
        }
        bool Current() {
            if(audit is null)return false;
            if(Visible()&&Authority()&&audit.RefreshAuthority(archive,question.Text,true))return true;
            if(Visible())RevokeDisplay();
            return false;
        }
        void Invalidate() {prepared=null;audit?.InvalidatePreview();preview.Clear();copy.Enabled=export.Enabled=false;}
        NexusRepositoryAuditCase.Turn? SelectedTurn()=>history.SelectedItem is TurnRow row?row.Turn:null;
        void RefreshResults() {
            results.BeginUpdate();results.Items.Clear();
            if(audit is not null)foreach(var s in audit.Browse(filter.Text))results.Items.Add(new RangeRow(s));
            results.EndUpdate();
        }
        void Refresh() {
            if(!Visible())return;
            updating=true;
            int? number=SelectedTurn()?.Number??audit?.History.LastOrDefault()?.Number;
            var oldRefs=refs.SelectedItems.Cast<TurnRow>().Select(x=>x.Turn.Number).ToHashSet();
            bool authorized=Authority();
            bool active=authorized&&audit is not null&&!busy;
            start.Enabled=restore.Enabled=authorized&&!busy&&audit is null;
            question.ReadOnly=!authorized||busy||audit is not null;
            gemini.Enabled=authorized&&!busy;
            save.Enabled=filter.Enabled=results.Enabled=viewRange.Enabled=add.Enabled=basket.Enabled=remove.Enabled=clear.Enabled=
                recipient.Enabled=refs.Enabled=prepare.Enabled=history.Enabled=active;
            history.Items.Clear();refs.Items.Clear();basket.Items.Clear();
            if(audit is not null) {
                foreach(var s in chosen.Values)basket.Items.Add(new RangeRow(s));
                foreach(var t in audit.History) {
                    var r=new TurnRow(t);history.Items.Add(r);if(t.Number==number)history.SelectedItem=r;
                    if(t.OwnerAttributedReply is not null) {
                        int index=refs.Items.Add(r);if(oldRefs.Contains(t.Number))refs.SetSelected(index,true);
                    }
                }
                var repo=audit.RepositoryCoverage()!;
                var g=audit.Coverage(NexusRepositoryAuditCase.Reviewer.Gemini)!;
                var r2=audit.Coverage(NexusRepositoryAuditCase.Reviewer.Gru)!;
                string Show(NexusRepositoryAuditCase.ReviewerCoverage c)=>c.Reviewer+": "+c.PreparedTurns+" preparati · "+
                    c.OwnerSubmittedTurns+" trasferiti dichiarati · "+c.ImportedReplies+" risposte attribuite · "+
                    c.OwnerSubmittedRanges+"/"+repo.Segments+" segmenti dichiarati · "+c.MatchedQuoteRanges+" citazioni locali";
                coverage.Text=repo.VerifiedFiles+"/"+repo.TrackedFiles+" file verificati; "+repo.ExcludedFiles+" esclusi. "+
                    "\n"+Show(g)+"\n"+Show(r2)+"\nLettura esterna non verificata."+
                    (audit.OwnerImportedCheckpoint?" Stato precedente importato dal proprietario, non osservato da Nexus.":"");
            } else coverage.Text="Nessun caso aperto.";
            RefreshResults();
            var selected=SelectedTurn();
            quoteRange.Items.Clear();
            if(selected is not null&&audit is not null) {
                foreach(var id in selected.Segments) {
                    var row=audit.Browse("").Single(s=>s.Id==id);quoteRange.Items.Add(new RangeRow(row));
                }
            }
            submitted.Enabled=active&&selected is {OwnerSubmitted:false};
            import.Enabled=active&&selected is {OwnerSubmitted:true,OwnerAttributedReply:null};
            response.Enabled=import.Enabled;
            readReply.Enabled=active&&selected?.OwnerAttributedReply is not null;
            verify.Enabled=quoteRange.Enabled=quote.Enabled=active&&selected?.OwnerAttributedReply is not null&&quoteRange.Items.Count>0;
            copy.Enabled=export.Enabled=active&&audit!.Current(prepared);
            updating=false;
        }
        async Task OpenCase(bool resume) {
            if(busy||audit is not null||!Authority()||!Visible())return;
            string brief=question.Text;string? path=null;
            if(resume) {
                using var picker=new OpenFileDialog{CheckFileExists=true,Multiselect=false,ValidateNames=true,Filter="Caso audit JSON|*.json"};
                if(picker.ShowDialog(form)!=DialogResult.OK)return;path=picker.FileName;
            }
            if(!Confirm(form,resume?
                "Riprendere un caso locale solo se lo stesso ZIP verificato corrisponde? Risposte e trasferimenti precedenti sono attribuiti dal proprietario, non autenticati.":
                "Aprire un caso con la domanda comune e l'indice dell'intero ambito già verificato? Il contenuto verrà usato solo per i lotti selezionati. Nessun invio."))return;
            if(!Authority()||!Visible())return;
            busy=true;Refresh();status.Text="Preparazione indice locale in corso…";
            try {
                // The worker has no reference to UI/clipboard/provider. Its
                // cancellation source stays alive until it has physically
                // settled even if the owner closes the modeless window.
                var worker=Task.Run<NexusRepositoryAuditCase?>(()=>{
                    if(!resume)return new NexusRepositoryAuditCase(archive,brief,true,token);
                    using var stream=NexusLocalContextArchive.OpenSelectedInput(path!);
                    if(stream.Length is <1 or >NexusRepositoryAuditCase.MaxCheckpointBytes)return null;
                    var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
                    return stream.ReadByte()==-1?NexusRepositoryAuditCase.Restore(archive,bytes,true,token):null;
                },token);
                openWorker=worker;
                var ready=await worker;
                if(!Visible()||!Authority()){ready?.Revoke();return;}
                audit=ready;dirty=false;if(ready is not null)question.Text=ready.Brief;
                status.Text=ready is null?"Caso rifiutato: identità, ricevute o formato non corrispondenti.":"Caso locale pronto. Seleziona i file pertinenti.";
            } catch(NexusLocalContextArchive.Rejected ex) {if(Visible())status.Text=ex.Message;}
            catch(OperationCanceledException) {if(Visible())status.Text="Preparazione annullata.";}
            catch {if(Visible())status.Text="Impossibile preparare o riprendere il caso locale.";}
            finally {openWorker=null;if(Visible()){busy=false;Refresh();}}
        }
        start.Click+=async (_,_)=>await OpenCase(false);restore.Click+=async (_,_)=>await OpenCase(true);
        gemini.Click+=(_,_)=>{
            if(!Visible()||!Authority())return;
            status.Text=NexusGeminiSystemBrowser.Open() switch {
                NexusGeminiSystemBrowser.Result.Requested=>"Apertura richiesta al browser di sistema. Nessun dato del caso è stato trasferito.",
                NexusGeminiSystemBrowser.Result.Elevated=>"Riapri ADS Kill senza Esegui come amministratore.",
                _=>"Impossibile aprire Gemini. Apri manualmente https://gemini.google.com/."
            };
        };
        filter.TextChanged+=(_,_)=>{if(!updating&&Current())RefreshResults();};
        add.Click+=(_,_)=>{
            if(!Current())return;var picked=results.SelectedItems.Cast<RangeRow>().Select(x=>x.Range).ToArray();
            if(chosen.Keys.Union(picked.Select(x=>x.Id)).Count()>NexusRepositoryAuditLedger.MaxRecords){status.Text="Massimo 6 segmenti; nessuna omissione.";return;}
            foreach(var s in picked)chosen[s.Id]=s;Invalidate();Refresh();
        };
        remove.Click+=(_,_)=>{if(!Current())return;foreach(var row in basket.SelectedItems.Cast<RangeRow>().ToArray())chosen.Remove(row.Range.Id);Invalidate();Refresh();};
        clear.Click+=(_,_)=>{if(!Current())return;chosen.Clear();Invalidate();Refresh();};
        void ShowText(string title,string text) {
            using var dialog=new Form{Text=title,Width=700,Height=520,StartPosition=FormStartPosition.CenterParent};
            var input=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Text=text};
            dialog.Controls.Add(input);detailWindow=dialog;
            try {dialog.ShowDialog(form);}
            finally {if(!input.IsDisposed)input.Clear();detailWindow=null;}
        }
        viewRange.Click+=(_,_)=>{if(Current()&&results.SelectedItem is RangeRow row&&audit!.ReadRange(row.Range.Id) is {} text)ShowText(row.ToString(),text);};
        recipient.SelectedIndexChanged+=(_,_)=>{if(!updating)Invalidate();};
        refs.SelectedIndexChanged+=(_,_)=>{if(!updating)Invalidate();};
        history.SelectedIndexChanged+=(_,_)=>{if(!updating){response.Clear();quote.Clear();Refresh();}};
        prepare.Click+=(_,_)=>{
            if(!Current()||recipient.SelectedItem is not NexusRepositoryAuditCase.Reviewer target){status.Text="Scegli destinatario.";return;}
            var replyIds=refs.SelectedItems.Cast<TurnRow>().Select(x=>x.Turn.Number).ToArray();
            Invalidate();
            prepared=audit!.Prepare(target,chosen.Keys.ToArray(),replyIds,true);
            if(prepared is null)status.Text="Lotto vuoto, oltre budget (32768 byte totali), troppi riferimenti o limite cronologia. Riduci la selezione.";
            else {preview.Text=prepared.Text;status.Text="Anteprima "+prepared.Bytes+" byte · SHA256 "+prepared.Sha256;}
            Refresh();
        };
        bool LocalExport(byte[] bytes,bool checkpoint,Func<bool> stillExact,out string? path) {
            path=null;
            using var folder=new FolderBrowserDialog{Description="Scegli cartella padre locale NON sincronizzata",ShowNewFolderButton=false};
            if(folder.ShowDialog(form)!=DialogResult.OK)return false;
            if(!Confirm(form,checkpoint?"Salvare il caso con domanda e risposte attribuite in una nuova cartella locale? Può contenere dati da non condividere. Nessun upload.":
                "Esportare esattamente il lotto mostrato in una nuova cartella locale? Nessun upload."))return false;
            if(!Current()||!stillExact())return false;
            try {path=archive.ExportSharedAuditFile(folder.SelectedPath,bytes,checkpoint,true,token);return true;}
            catch {status.Text="Esportazione locale non riuscita; non usare cartelle incomplete.";return false;}
        }
        copy.Click+=(_,_)=>{
            if(!Current()||prepared is not {} p||!audit!.Current(p))return;
            if(!Confirm(form,"Copiare esattamente il lotto #"+p.Number+" per "+p.Recipient+" negli appunti? Incollerai tu. Nessun invio."))return;
            if(!Current()||!audit!.Current(p))return;
            try {
                Clipboard.SetText(p.Text,TextDataFormat.UnicodeText);
                string? observed=Clipboard.ContainsText(TextDataFormat.UnicodeText)?
                    Clipboard.GetText(TextDataFormat.UnicodeText):null;
                if(!Current()||!audit!.Current(p)||audit.RecordClipboardHandoff(p,observed,true) is null) {
                    status.Text="Rilettura degli appunti non corrispondente. Nessuna ricevuta creata; riprova prima di incollare.";
                    return;
                }
                dirty=true;Invalidate();status.Text="Copiato localmente. Trasferisci tu al destinatario e dichiara il trasferimento.";Refresh();
            } catch {status.Text="Appunti non disponibili o non riletti. Nessuna ricevuta creata; non incollare prima di riprovare.";}
        };
        export.Click+=(_,_)=>{
            if(!Current()||prepared is not {} p||!audit!.Current(p))return;
            var bytes=Encoding.UTF8.GetBytes(p.Text);
            if(!LocalExport(bytes,false,()=>audit!.Current(p),out var path)||!Current()||!audit!.Current(p))return;
            if(audit.RecordExportHandoff(p,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),true) is null)return;
            dirty=true;Invalidate();status.Text="Lotto locale verificato: "+path+"\nNessun invio.";Refresh();
        };
        save.Click+=(_,_)=>{
            if(!Current())return;
            if(audit!.ExportCheckpoint(true) is not {} bytes){status.Text="Caso oltre il limite della ricevuta.";return;}
            if(LocalExport(bytes,true,()=>audit!.ExportCheckpoint(true) is {} current&&current.AsSpan().SequenceEqual(bytes),out var path)){dirty=false;status.Text="Caso locale salvato: "+path;}
        };
        submitted.Click+=(_,_)=>{
            if(!Current()||SelectedTurn() is not {} t||!Confirm(form,"Dichiari di aver trasferito il lotto #"+t.Number+" a "+t.Recipient+"? Non stai confermando che lo abbia letto."))return;
            if(Current()&&audit!.DeclareSubmitted(t,true)){dirty=true;Invalidate();status.Text="Dichiarazione locale registrata.";Refresh();}
        };
        readReply.Click+=(_,_)=>{if(Current()&&SelectedTurn() is {} t&&t.OwnerAttributedReply is {} text)ShowText("Risposta attribuita a "+t.Recipient,text);};
        import.Click+=(_,_)=>{
            if(!Current()||SelectedTurn() is not {} t||!Confirm(form,"Importare il testo come risposta attribuita da te a "+t.Recipient+" per il lotto #"+t.Number+"? Nessuna verifica identità."))return;
            if(Current()&&audit!.ImportReply(t,response.Text,true)){dirty=true;response.Clear();Invalidate();status.Text="Risposta attribuita importata. Puoi inoltrarla all'altro revisore selezionandola nei riferimenti.";Refresh();}
            else status.Text="Risposta rifiutata: controlla lotto, dichiarazione e limite 8192 byte.";
        };
        verify.Click+=(_,_)=>{
            if(!Current()||SelectedTurn() is not {} t||quoteRange.SelectedItem is not RangeRow row)return;
            if(audit!.MatchQuote(t,row.Range.Id,quote.Text,true)){dirty=true;quote.Clear();Invalidate();status.Text="Citazione esatta verificata nei byte locali; non è prova di lettura esterna.";Refresh();}
            else status.Text="Citazione non esatta, ambigua, troppo corta, già registrata o assente dalla risposta attribuita.";
        };
        form.FormClosing+=(_,e)=>{
            if(dirty&&audit is not null&&(e.CloseReason is CloseReason.UserClosing or CloseReason.FormOwnerClosing)&&
                !Confirm(form,"Chiudere senza salvare le ultime modifiche del caso? Scegli No e Salva caso JSON locale per conservarle.")){e.Cancel=true;return;}
        };
        form.Disposed+=(_,_)=>{
            monitor.Stop();monitor.Dispose();
            session.Revoke();audit?.Revoke();
            try {cancellation.Cancel();}catch(AggregateException){}
            if(openWorker is {IsCompleted:false} pending)
                _=pending.ContinueWith(_=>cancellation.Dispose(),CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            else cancellation.Dispose();
        };
        monitor.Tick+=(_,_)=>{if(Visible()&&!Authority())RevokeDisplay();};
        form.Shown+=(_,_)=>{Refresh();monitor.Start();};
        return form;
    }
}
