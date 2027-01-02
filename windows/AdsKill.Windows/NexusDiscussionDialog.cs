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
        var attachments=request.Context?.Attachments;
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
            "/"+archive.Entries.Count+" file locali verificati. "+(attachments is null?
                "Solo segmenti scelti esplicitamente, non accesso esterno integrale.":
                "Manifesto TXT completi della sola selezione verificata; allegati manuali, lettura non verificata.")));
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
        if(archive is not null&&attachments is null) {
            panel.Controls.Add(Line("Scegli segmenti comuni prima del primo trasferimento; stessa evidenza per tutti. "+
                "Massimo 8000 byte serializzati, nessun taglio automatico. Se non entra, riduci la selezione."));
            panel.Controls.Add(filter);panel.Controls.Add(sources);panel.Controls.Add(selectEvidence);panel.Controls.Add(evidenceState);
        }

        var openAttachments=Button("Apri TXT e scheda del prossimo revisore");
        var declareAttachments=Button("Dichiaro tutti gli allegati nel turno corrente");
        var attachmentState=Line("Nessuna dichiarazione di allegati per il turno.");
        if(attachments is not null) {
            panel.Controls.Add(Line("Manifesto comune congelato. Per ogni turno controlla la conversazione/account esatti; allega manualmente indice e tutte le parti, oppure conferma che siano ancora disponibili nella stessa conversazione. Non dimostra lettura o invio."));
            panel.Controls.Add(Row(openAttachments,declareAttachments));panel.Controls.Add(attachmentState);
        }
        var progress=Line("");progress.AccessibleName="Fase e turno discussione";panel.Controls.Add(progress);
        var prepare=Button("Prepara prossimo turno");panel.Controls.Add(prepare);
        var preview=Box("Anteprima esatta del turno",NexusDiscussionCase.MaxPacketBytes,130);
        preview.ReadOnly=true;panel.Controls.Add(preview);
        var copy=Button("Conferma copia e apri scheda");var declared=Button("Dichiaro lotto trasferito");
        var recopy=Button("Ricopia turno in attesa");recopy.Enabled=false;
        panel.Controls.Add(Row(copy,recopy,declared));
        var response=Box("Incolla risposta attribuita (max 1536 byte UTF-8)",NexusDiscussionCase.MaxReplyBytes+1,90);panel.Controls.Add(response);
        var import=Button("Importa risposta attribuita");panel.Controls.Add(import);
        var history=Box("Cronologia attribuita e sintesi (non verificata)",int.MaxValue,160);
        history.ReadOnly=true;panel.Controls.Add(history);
        var saveTranscript=Button("Salva discussione conclusa in locale");saveTranscript.Enabled=false;panel.Controls.Add(saveTranscript);
        var stop=Button("Stop / revoca discussione");var close=Button("Chiudi");close.Click+=(_,_)=>form.Close();
        form.CancelButton=close;panel.Controls.Add(Row(stop,close));

        var cancellation=new CancellationTokenSource();
        var monitor=new System.Windows.Forms.Timer{Interval=200};
        var token=cancellation.Token;
        NexusDiscussionCase? discussion=null;
        NexusDiscussionCase.Packet? prepared=null,pending=null;
        Task<NexusRepositoryAuditLedger>? openWorker=null;
        Task<NexusDiscussionAttachmentScope.VerifiedCheck?>? attachmentWorker=null;
        NexusDiscussionCase.AttachmentTicket? attachmentTicket=null;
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
            bool attachmentReady=attachments is null||discussion?.AttachmentsDeclared==true;
            openAttachments.Enabled=attachments is not null&&running&&pending is null;
            declareAttachments.Enabled=attachments is not null&&running&&pending is null&&attachmentTicket is not null&&!attachmentReady;
            prepare.Enabled=running&&pending is null&&attachmentReady;
            copy.Enabled=running&&pending is null&&prepared is not null&&discussion!.IsCurrent(prepared);
            recopy.Enabled=running&&pending is not null&&discussion!.CanRecopy(pending);
            declared.Enabled=running&&pending is not null&&state!.AwaitingTransfer;
            response.Enabled=import.Enabled=running&&pending is not null&&state!.AwaitingReply;
            filter.Enabled=sources.Enabled=selectEvidence.Enabled=running&&archive is not null&&attachments is null&&!sourceFrozen;
            saveTranscript.Enabled=active&&!busy&&state?.Phase==NexusDiscussionCase.Phase.Completed;
            stop.Enabled=active&&(busy||discussion is not null)&&state?.Phase!=NexusDiscussionCase.Phase.Revoked;
            progress.Text=state is null?"":PhaseName(state.Phase)+" · "+state.ImportedReplies+"/"+state.TotalTurns+
                " risposte attribuite"+(state.NextRecipient is int id?" · prossimo: "+NameOf(id):"")+
                (state.AwaitingTransfer?" · copia locale, consegna non dichiarata":state.AwaitingReply?" · consegna dichiarata; risposta da importare":"");
            if(state?.Phase==NexusDiscussionCase.Phase.Completed&&status.Text=="Risposta attribuita importata. Prepara il prossimo turno.")
                status.Text="Sintesi importata come risposta attribuita, non verificata. Nessun altro turno.";
            if(state?.Phase==NexusDiscussionCase.Phase.Completed)stop.Enabled=active&&!busy;
        }
        void ClearRevoked(string reason) {
            monitor.Stop();revoked=true;request.Revoke();discussion?.Stop();discussion=null;
            prepared=pending=null;attachmentTicket=null;busy=false;dirty=false;
            question.Clear();response.Clear();preview.Clear();history.Clear();filter.Clear();sources.Items.Clear();
            evidenceState.Text=attachmentState.Text="Contesto revocato.";status.Text=reason;
            Refresh();
            try{cancellation.Cancel();}catch(AggregateException){}
        }
        void RenderHistory() {
            if(!ReviewReady())return;
            history.Text=string.Join("\r\n\r\n",discussion!.History.Select(r=>
                "#"+r.Turn+" · "+PhaseName(r.Phase)+" · "+NameOf(r.Recipient)+
                " · risposta attribuita (non verificata)\r\nSHA256 pacchetto: "+r.PacketSha256+"\r\n"+r.OwnerAttributedText));
        }

        // A bounded receipt recheck runs off the UI thread, once per explicit
        // action. The scope issues a single-use token; no timer polls disk.
        async Task WithReceipt(Action<NexusDiscussionAttachmentScope.VerifiedCheck?> action) {
            if(attachments is null){action(null);return;}
            if(busy||!ReviewReady()||attachments.BeginCheck() is not {} requestCheck)return;
            busy=true;Refresh();
            try {
                var worker=Task.Run(()=>attachments.Verify(requestCheck,token),token);
                attachmentWorker=worker;var check=await worker;
                if(ReviewReady()&&check is not null)action(check);
                else if(Visible())ClearRevoked("Ricevuta TXT o autorizzazione non più valida. Discussione revocata.");
            } catch(OperationCanceledException) {if(Visible())ClearRevoked("Verifica annullata. Discussione revocata.");}
            catch {if(Visible())ClearRevoked("Verifica TXT non riuscita. Discussione revocata.");}
            finally {attachmentWorker=null;if(Visible()){busy=false;Refresh();}}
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
                else if(attachments is not null)discussion=NexusDiscussionCase.CreateWithAttachments(brief,ids,moderator.Serial,true,Authority,request.Context!,true);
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
                    archive is null?"Pronto. Prepara la prima risposta indipendente.":
                    attachments is not null?"Pronto. Apri i TXT per il prossimo revisore e dichiara gli allegati.":"Pronto. Conferma i segmenti comuni.";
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
        openAttachments.Click+=async (_,_)=>{
            if(attachments is null||!ReviewReady()||pending is not null||discussion!.Status().NextRecipient is not int recipient)return;
            if(!Confirm(form,"Aprire cartella TXT verificata e scheda di "+NameOf(recipient)+
                "? Nessun caricamento, incollaggio o invio automatico."))return;
            await WithReceipt(check=>{
                InvalidatePreview();attachmentTicket=null;
                var ticket=discussion!.PrepareAttachments(true,check);
                if(ticket is null||ticket.Recipient!=recipient||!OperatingSystem.IsWindows()||HostsElevation.IsElevated()) {
                    attachmentState.Text="Apertura TXT non autorizzata.";return;
                }
                try {
                    var opened=NexusLocalContextShell.RequestOpen(attachments.Receipt,System.Diagnostics.Process.Start);
                    if(!ReviewReady()||!request.OpenRecipient(recipient)) {
                        attachmentState.Text="Scheda non disponibile. Nessun allegato dichiarato.";return;
                    }
                    attachmentTicket=ticket;attachmentState.Text=opened+" Controlla la conversazione di "+NameOf(recipient)+
                        " e allega manualmente tutti i "+attachments.Receipt.Files.Count+" TXT.";
                } catch {attachmentState.Text="Cartella non aperta. Nessun allegato dichiarato.";}
            });
        };
        declareAttachments.Click+=async (_,_)=>{
            if(attachments is null||!ReviewReady()||attachmentTicket is not {} ticket)return;
            if(!Confirm(form,"Dichiari che indice e tutte le parti TXT di questo manifesto sono allegati o ancora disponibili "+
                "nella stessa conversazione/account esatti di "+NameOf(ticket.Recipient)+" per il turno #"+ticket.Turn+
                "? Questa dichiarazione non prova invio, disponibilità o lettura."))return;
            await WithReceipt(check=>{
                if(discussion!.DeclareAttachments(ticket,true,check))attachmentState.Text=
                    "Allegati dichiarati per "+NameOf(ticket.Recipient)+" · turno "+ticket.Turn+" · lettura non verificata.";
                else attachmentState.Text="Dichiarazione non valida.";
            });
        };
        prepare.Click+=async (_,_)=>{
            if(!ReviewReady()||pending is not null)return;
            await WithReceipt(check=>{
                InvalidatePreview();
                prepared=discussion!.Prepare(true,check);
                if(prepared is {} packet) {
                    preview.Text=packet.Text;status.Text="Anteprima "+packet.Bytes+" byte · destinazione "+NameOf(packet.Recipient)+
                        " · SHA256 "+packet.Sha256;
                } else status.Text="Anteprima non disponibile: verifica evidenza comune, fase e limiti.";
                Refresh();
            });
        };
        copy.Click+=async (_,_)=>{
            if(!ReviewReady()||prepared is not {} p||!discussion!.IsCurrent(p))return;
            if(!Confirm(form,"Copiare esattamente il turno #"+p.Turn+" per "+NameOf(p.Recipient)+
                " e aprire quella scheda? Nessun incollaggio o invio automatico."))return;
            await WithReceipt(check=>{
                if(!ReviewReady()||!discussion!.AuthorizeClipboard(p,true,check))return;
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
            });
        };
        recopy.Click+=async (_,_)=>{
            if(!ReviewReady()||busy||pending is not {} p||!discussion!.CanRecopy(p))return;
            if(!Confirm(form,"Ricopiare lo stesso turno #"+p.Turn+" per "+NameOf(p.Recipient)+
                "? Sostituisce gli appunti locali. Nessun nuovo turno, apertura scheda o invio."))return;
            await WithReceipt(check=>{
                if(!ReviewReady())return;
                bool copied=discussion!.RecopyPending(p,true,check,text=>{
                    Clipboard.SetText(text,TextDataFormat.UnicodeText);
                    return Clipboard.ContainsText(TextDataFormat.UnicodeText)?Clipboard.GetText(TextDataFormat.UnicodeText):null;
                });
                status.Text=copied?"Stesso turno ricopiato e verificato; consegna non dichiarata. Incolla e invia tu.":
                    "Ricopia non verificato; nessun nuovo turno o invio. Non incollare.";
                Refresh();
            });
        };
        declared.Click+=async (_,_)=>{
            if(!ReviewReady()||pending is not {} p||
                !Confirm(form,"Dichiari di aver trasferito il turno #"+p.Turn+" a "+NameOf(p.Recipient)+"? Non prova la lettura."))return;
            await WithReceipt(check=>{
                if(ReviewReady()&&discussion!.DeclareTransfer(p,true,check))status.Text="Trasferimento dichiarato. Incolla qui la risposta attribuita.";
                Refresh();
            });
        };
        import.Click+=async (_,_)=>{
            if(!ReviewReady()||pending is not {} p||
                !Confirm(form,"Attribuire questa risposta a "+NameOf(p.Recipient)+" per il turno #"+p.Turn+"? Identità e lettura non verificate."))return;
            string reply=response.Text;
            await WithReceipt(check=>{
                if(ReviewReady()&&response.Text==reply&&discussion!.ImportReply(p,reply,true,check)) {
                    response.Clear();pending=null;preview.Clear();dirty=true;RenderHistory();
                    attachmentTicket=null;attachmentState.Text="Nessuna dichiarazione di allegati per il prossimo turno.";
                    status.Text="Risposta attribuita importata. Prepara il prossimo turno.";
                } else status.Text="Risposta non valida: controlla limite, contenuto e trasferimento.";
                Refresh();
            });
        };
        saveTranscript.Click+=async (_,_)=>{
            if(!ReviewReady()||busy||discussion!.Status().Phase!=NexusDiscussionCase.Phase.Completed)return;
            using var folder=new FolderBrowserDialog{Description="Scegli cartella locale NON sincronizzata per la discussione conclusa",ShowNewFolderButton=false};
            if(folder.ShowDialog(form)!=DialogResult.OK||!ReviewReady())return;
            string parent=folder.SelectedPath;
            if(!Confirm(form,"Salvare domanda, evidenza comune e tutte le risposte attribuite nella nuova cartella locale scelta? "+
                "Revisori numerati nell’ordine iniziale; nomi e account non esportati. Nessun invio o ripresa automatica. Il file rimane sul disco anche se revochi o chiudi la discussione; "+
                "non dimostra lettura, identità o consegna esterna."))return;
            await WithReceipt(check=>{
                if(!ReviewReady()||discussion!.CompletedTranscript(true,check) is not {} bytes) {
                    status.Text="Discussione non più valida o oltre il limite; nessun salvataggio.";return;
                }
                try {
                    string path=NexusLocalContextArchive.ExportDiscussionTranscript(parent,bytes,true,ReviewReady);
                    status.Text="Discussione locale salvata e riletta: "+path;
                } catch {status.Text="Salvataggio locale non completato. Verifica la cartella scelta; un tentativo interrotto può lasciare una cartella .incomplete.";}
            });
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
        // Modeless Close disposes the form; a caller may still legally dispose
        // its reference again. Teardown must cancel/dispose each CTS only once.
        bool teardownStarted=false;
        form.Disposed+=(_,_)=>{
            if(teardownStarted)return;
            teardownStarted=true;
            monitor.Stop();monitor.Dispose();request.Revoke();discussion?.Stop();
            try{cancellation.Cancel();}catch(AggregateException){}
            var workers=new Task?[]{openWorker,attachmentWorker}.Where(w=>w is {IsCompleted:false}).Cast<Task>().ToArray();
            if(workers.Length>0)
                _=Task.WhenAll(workers).ContinueWith(_=>cancellation.Dispose(),CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            else cancellation.Dispose();
        };
        form.Shown+=(_,_)=>{Refresh();monitor.Start();};
        return form;
    }
}
