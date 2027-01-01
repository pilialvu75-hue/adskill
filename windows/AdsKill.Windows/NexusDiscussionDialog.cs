namespace AdsKill.Windows;

// Modeless local discussion host. Actual provider paste, send and response
// selection remain deliberate owner actions. No provider/DOM APIs.
internal static class NexusDiscussionDialog
{
    private sealed record SourceRow(NexusRepositoryAuditLedger.Segment Segment) {
        public override string ToString()=>Segment.Path+" · segmento "+Segment.Id+" · "+Segment.Bytes+" byte";
    }
    private static Label Line(string text)=>new(){Text=text,AutoSize=true,UseMnemonic=false,MaximumSize=new(650,0),Margin=new(3,8,3,3)};
    private static Button Button(string text)=>new(){Text=text,AutoSize=true};
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,MaximumSize=new(660,0)};
        row.Controls.AddRange(controls);return row;
    }
    private static TextBox Box(string name,int max,int height=0)=>new(){Width=650,Height=height>0?height:26,
        Multiline=height>0,ScrollBars=height>0?ScrollBars.Both:ScrollBars.None,MaxLength=max,
        WordWrap=true,AccessibleName=name,PlaceholderText=name};
    private static bool Confirm(Form form,string text)=>MessageBox.Show(form,text,"AIVEXUS Nexus",
        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;

    internal static Form? Create(NexusDiscussionRequest request,Func<bool> ownerAlive) {
        if(!ownerAlive()||!request.TryOpen()){request.Revoke();return null;}
        bool Authority()=>ownerAlive()&&request.Current();
        var archive=request.Context?.Archive;
        var form=new Form{Text="Nexus · discussione di gruppo",Width=735,Height=840,
            MinimumSize=new(700,500),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new(12)};
        form.Controls.Add(panel);
        panel.Controls.Add(Line("Revisori locali: "+string.Join(" · ",request.Members.Select(m=>m.Caption))+
            "\nMassimo "+(2*request.Members.Count+1)+" turni: risposte indipendenti, critiche, sintesi. "+
            "Relay MANUALE: nessuna chiamata, invio, lettura o spesa automatica da Nexus. "+
            "Incolla e invia tu nelle schede autorizzate; i limiti del provider restano quelli del tuo account. "+
            "Non inserire credenziali o dati privati."));
        panel.Controls.Add(Line(archive is null?"Nessun repository richiesto. Puoi discutere una domanda generale.":
            archive.Snapshot.Repository+" · commit "+archive.Snapshot.Commit+" · "+archive.SelectedCount+
            "/"+archive.Entries.Count+" file locali verificati. Solo segmenti scelti esplicitamente, non accesso esterno integrale."));
        // Leave one overflow sentinel character; the model rejects byte/JSON overflows.
        // WinForms paste otherwise truncates ASCII at the exact accepted limit.
        var question=Box("Domanda unica del gruppo",NexusDiscussionCase.MaxQuestionBytes+1,65);panel.Controls.Add(question);
        var synthesizer=new ComboBox{Width=350,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Revisore per la sintesi"};
        synthesizer.Items.AddRange(request.Members.Cast<object>().ToArray());
        panel.Controls.Add(Row(Line("Sintesi affidata a"),synthesizer));
        var start=Button("Avvia discussione");panel.Controls.Add(start);
        var status=Line("Nessuna discussione avviata.");status.AccessibleName="Stato discussione";panel.Controls.Add(status);

        var filter=Box("Cerca percorso fonte",400);
        var sources=new ListBox{Width=650,Height=100,IntegralHeight=false,HorizontalScrollbar=true,
            SelectionMode=SelectionMode.MultiExtended,AccessibleName="Segmenti comuni verificati"};
        var selectEvidence=Button("Conferma segmenti comuni");
        var evidenceState=Line(archive is null?"Nessun repository.":"Nessun segmento ancora selezionato.");
        if(archive is not null) {
            panel.Controls.Add(Line("Scegli segmenti comuni prima del primo trasferimento; stessa evidenza per tutti. "+
                "Massimo 8000 byte serializzati, nessun taglio automatico. Se non entra, riduci la selezione."));
            panel.Controls.Add(filter);panel.Controls.Add(sources);panel.Controls.Add(selectEvidence);panel.Controls.Add(evidenceState);
        }

        var progress=Line("");progress.AccessibleName="Fase e turno discussione";panel.Controls.Add(progress);
        var prepare=Button("Prepara prossimo turno");panel.Controls.Add(prepare);
        var preview=Box("Anteprima esatta del turno",NexusDiscussionCase.MaxPacketBytes,130);
        preview.ReadOnly=true;panel.Controls.Add(preview);
        var copy=Button("Conferma copia e apri scheda");var declared=Button("Dichiaro lotto trasferito");
        panel.Controls.Add(Row(copy,declared));
        var response=Box("Incolla risposta attribuita (max 1536 byte UTF-8)",NexusDiscussionCase.MaxReplyBytes+1,90);panel.Controls.Add(response);
        var import=Button("Importa risposta attribuita");panel.Controls.Add(import);
        var history=Box("Cronologia attribuita e sintesi (non verificata)",int.MaxValue,160);
        history.ReadOnly=true;panel.Controls.Add(history);
        var stop=Button("Stop / revoca discussione");var close=Button("Chiudi");close.Click+=(_,_)=>form.Close();
        form.CancelButton=close;panel.Controls.Add(Row(stop,close));

        var cancellation=new CancellationTokenSource();
        var monitor=new System.Windows.Forms.Timer{Interval=200};
        var token=cancellation.Token;
        NexusDiscussionCase? discussion=null;
        NexusDiscussionCase.Packet? prepared=null,pending=null;
        Task<NexusRepositoryAuditLedger>? openWorker=null;
        bool busy=false,dirty=false,sourceFrozen=false,revoked=false;
        bool Visible()=>!form.IsDisposed&&!form.Disposing&&form.Visible&&!token.IsCancellationRequested;
        string NameOf(int id)=>request.Members.FirstOrDefault(m=>m.Serial==id)?.Caption??"Scheda non disponibile";
        string PhaseName(NexusDiscussionCase.Phase phase)=>phase switch {
            NexusDiscussionCase.Phase.Independent=>"Risposta indipendente",
            NexusDiscussionCase.Phase.Critique=>"Critica reciproca",
            NexusDiscussionCase.Phase.Synthesis=>"Sintesi",
            NexusDiscussionCase.Phase.Completed=>"Conclusa",
            _=>"Revocata"
        };
        bool Current()=>Visible()&&!revoked&&Authority();
        bool ReviewReady()=>Current()&&discussion is not null;
        void InvalidatePreview(){prepared=null;preview.Clear();}
        void RefreshSources() {
            if(archive is null)return;
            sources.BeginUpdate();sources.Items.Clear();
            if(ReviewReady())foreach(var range in discussion!.BrowseEvidence(filter.Text))sources.Items.Add(new SourceRow(range));
            sources.EndUpdate();
        }
        void Refresh() {
            if(!Visible())return;
            bool active=!revoked&&Authority();
            start.Enabled=active&&!busy&&discussion is null;
            question.ReadOnly=!start.Enabled;synthesizer.Enabled=start.Enabled;
            var state=discussion?.Status();
            bool running=active&&!busy&&state is not null&&state.Phase!=NexusDiscussionCase.Phase.Completed&&
                state.Phase!=NexusDiscussionCase.Phase.Revoked;
            prepare.Enabled=running&&pending is null;
            copy.Enabled=running&&pending is null&&prepared is not null&&discussion!.IsCurrent(prepared);
            declared.Enabled=running&&pending is not null&&state!.AwaitingTransfer;
            response.Enabled=import.Enabled=running&&pending is not null&&state!.AwaitingReply;
            filter.Enabled=sources.Enabled=selectEvidence.Enabled=running&&archive is not null&&!sourceFrozen;
            stop.Enabled=active&&(busy||discussion is not null)&&state?.Phase!=NexusDiscussionCase.Phase.Revoked;
            progress.Text=state is null?"":PhaseName(state.Phase)+" · "+state.ImportedReplies+"/"+state.TotalTurns+
                " risposte attribuite"+(state.NextRecipient is int id?" · prossimo: "+NameOf(id):"")+
                (state.AwaitingTransfer?" · copia locale, consegna non dichiarata":state.AwaitingReply?" · consegna dichiarata; risposta da importare":"");
            if(state?.Phase==NexusDiscussionCase.Phase.Completed)status.Text="Sintesi importata come risposta attribuita, non verificata. Nessun altro turno.";
        }
        void ClearRevoked(string reason) {
            monitor.Stop();revoked=true;request.Revoke();discussion?.Stop();discussion=null;
            prepared=pending=null;busy=false;dirty=false;
            question.Clear();response.Clear();preview.Clear();history.Clear();filter.Clear();sources.Items.Clear();
            evidenceState.Text="Contesto revocato.";status.Text=reason;
            Refresh();
            try{cancellation.Cancel();}catch(AggregateException){}
        }
        void RenderHistory() {
            if(!ReviewReady())return;
            history.Text=string.Join("\r\n\r\n",discussion!.History.Select(r=>
                "#"+r.Turn+" · "+PhaseName(r.Phase)+" · "+NameOf(r.Recipient)+
                " · risposta attribuita (non verificata)\r\nSHA256 pacchetto: "+r.PacketSha256+"\r\n"+r.OwnerAttributedText));
        }

        async Task Start() {
            if(!Current()||busy||discussion is not null)return;
            if(synthesizer.SelectedItem is not NexusDiscussionRequest.Member moderator){status.Text="Scegli il revisore per la sintesi.";return;}
            string brief=question.Text;var ids=request.Members.Select(m=>m.Serial).ToArray();
            if(!Confirm(form,"Avviare una sola discussione con "+ids.Length+" revisori? "+
                "Massimo "+(2*ids.Length+1)+" passaggi manuali; sintesi: "+moderator.Caption+
                ". Le risposte saranno attribuite da te, non autenticate."))return;
            if(!Current())return;
            busy=true;Refresh();status.Text="Preparazione discussione locale…";
            try {
                if(archive is null)discussion=NexusDiscussionCase.Create(brief,ids,moderator.Serial,true,Authority);
                else {
                    // The archive index worker touches only ZIP data; every
                    // group/recipient/UI check stays on the owning thread.
                    var worker=Task.Run(()=>archive.OpenDiscussionAudit(brief,true,token),token);
                    openWorker=worker;var ledger=await worker;
                    if(!Current()){ledger.Revoke();return;}
                    discussion=NexusDiscussionCase.FromPreparedLedger(brief,ids,moderator.Serial,true,Authority,archive,ledger,true);
                }
                dirty=discussion is not null;
                status.Text=discussion is null?"Domanda o autorizzazione non valida. Scegli revisore e domanda entro 2000 byte.":
                    archive is null?"Pronto. Prepara la prima risposta indipendente.":"Pronto. Conferma i segmenti comuni.";
                RefreshSources();
            } catch(NexusLocalContextArchive.Rejected ex) {if(Visible())status.Text=ex.Message;}
            catch(OperationCanceledException) {if(Visible())status.Text="Preparazione annullata.";}
            catch {if(Visible())status.Text="Impossibile iniziare la discussione locale.";}
            finally {openWorker=null;if(Visible()){busy=false;Refresh();}}
        }
        start.Click+=async (_,_)=>await Start();
        filter.TextChanged+=(_,_)=>{if(ReviewReady()&&!sourceFrozen)RefreshSources();};
        selectEvidence.Click+=(_,_)=>{
            if(!ReviewReady()||sourceFrozen)return;
            var ids=sources.SelectedItems.Cast<SourceRow>().Select(row=>row.Segment.Id).ToArray();
            InvalidatePreview();
            bool selected=discussion!.SelectCommonEvidence(ids,true);
            evidenceState.Text=selected?ids.Length+" segmenti locali selezionati per tutti. Controlla l'anteprima esatta.":
                "Selezione rifiutata; nessun precedente segmento mantenuto.";
            Refresh();
        };
        prepare.Click+=(_,_)=>{
            if(!ReviewReady()||pending is not null)return;
            InvalidatePreview();
            prepared=discussion!.Prepare(true);
            if(prepared is {} packet) {
                preview.Text=packet.Text;status.Text="Anteprima "+packet.Bytes+" byte · destinazione "+NameOf(packet.Recipient)+
                    " · SHA256 "+packet.Sha256;
            } else status.Text="Anteprima non disponibile: verifica evidenza comune, fase e limiti.";
            Refresh();
        };
        copy.Click+=(_,_)=>{
            if(!ReviewReady()||prepared is not {} p||!discussion!.IsCurrent(p))return;
            if(!Confirm(form,"Copiare esattamente il turno #"+p.Turn+" per "+NameOf(p.Recipient)+
                " e aprire quella scheda? Nessun incollaggio o invio automatico."))return;
            if(!ReviewReady()||!discussion!.IsCurrent(p))return;
            try {
                Clipboard.SetText(p.Text,TextDataFormat.UnicodeText);
                string? observed=Clipboard.ContainsText(TextDataFormat.UnicodeText)?Clipboard.GetText(TextDataFormat.UnicodeText):null;
                if(!ReviewReady()||!discussion!.RecordClipboard(p,observed,true)) {
                    status.Text="Appunti non corrispondenti. Nessuna ricevuta creata; non incollare.";return;
                }
            } catch {status.Text="Appunti non disponibili. Nessuna ricevuta creata; riprova.";return;}
            pending=p;prepared=null;dirty=sourceFrozen=true;
            status.Text=request.OpenRecipient(p.Recipient)?
                "Copia locale verificata; incolla e invia tu. Torna con Nexus per registrare il trasferimento.":
                "Copia locale verificata, ma scheda non disponibile. Nessun invio.";
            Refresh();
        };
        declared.Click+=(_,_)=>{
            if(!ReviewReady()||pending is not {} p||
                !Confirm(form,"Dichiari di aver trasferito il turno #"+p.Turn+" a "+NameOf(p.Recipient)+"? Non prova la lettura."))return;
            if(ReviewReady()&&discussion!.DeclareTransfer(p,true))status.Text="Trasferimento dichiarato. Incolla qui la risposta attribuita.";
            Refresh();
        };
        import.Click+=(_,_)=>{
            if(!ReviewReady()||pending is not {} p||
                !Confirm(form,"Attribuire questa risposta a "+NameOf(p.Recipient)+" per il turno #"+p.Turn+"? Identità e lettura non verificate."))return;
            if(ReviewReady()&&discussion!.ImportReply(p,response.Text,true)) {
                response.Clear();pending=null;preview.Clear();dirty=true;RenderHistory();
                status.Text="Risposta attribuita importata. Prepara il prossimo turno.";
            } else status.Text="Risposta non valida: controlla limite, contenuto e trasferimento.";
            Refresh();
        };
        stop.Click+=(_,_)=>{
            if(Current()&&Confirm(form,"Revocare questa discussione e cancellare domanda e risposte locali non salvate?")) {
                ClearRevoked("Discussione fermata. Nessun altro turno o trasferimento.");
            }
        };
        monitor.Tick+=(_,_)=>{if(Visible()&&!Authority())ClearRevoked("Partecipante, origine, intenzione o contesto cambiato. Discussione revocata.");};
        form.FormClosing+=(_,e)=>{
            if(dirty&&(e.CloseReason is CloseReason.UserClosing or CloseReason.FormOwnerClosing)&&
                !Confirm(form,"Chiudere e perdere la discussione locale? Questa anteprima non salva la cronologia."))e.Cancel=true;
        };
        form.Disposed+=(_,_)=>{
            monitor.Stop();monitor.Dispose();request.Revoke();discussion?.Stop();
            try{cancellation.Cancel();}catch(AggregateException){}
            if(openWorker is {IsCompleted:false} worker)
                _=worker.ContinueWith(_=>cancellation.Dispose(),CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            else cancellation.Dispose();
        };
        form.Shown+=(_,_)=>{Refresh();monitor.Start();};
        return form;
    }
}
