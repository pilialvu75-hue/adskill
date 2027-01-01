namespace AdsKill.Windows;

// Local archive preparation only, no browser automation or transfer.
internal static class NexusLocalContextDialog
{
    private sealed record FileRow(NexusLocalContextArchive.PreviewEntry Entry) {
        public override string ToString()=> (Entry.Selected?"VERIFICATO ":"ESCLUSO ")+
            Entry.Path+" · "+Entry.Bytes+" B · "+Entry.BlobSha+
            (Entry.Selected?"":" · dimensione/motivo dichiarati: "+Entry.ExcludedReason);
    }
    private static Label Line(string text)=>new(){Text=text,AutoSize=true,UseMnemonic=false,
        MaximumSize=new(650,0),Margin=new(3,8,3,3)};
    private static TextBox Input(string name,int max)=>new(){Width=640,MaxLength=max+1,
        PlaceholderText=name,AccessibleName=name};
    private static Button Button(string text)=>new(){Text=text,AutoSize=true};
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,MaximumSize=new(660,0)};
        row.Controls.AddRange(controls);return row;
    }
    internal static NexusSharedAuditSession? Open(Form owner,Func<NexusLocalContextArchive.Identity?> nativeCurrent,string? suggestedRepository,bool forDiscussion=false) {
        NexusSharedAuditSession? sharedSession=null;
        using var form=new Form{Text="Nexus · contesto repository offline",Width=735,Height=820,
            MinimumSize=new(700,500),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,
            WrapContents=false,Padding=new(12)};
        form.Controls.Add(panel);
        panel.Controls.Add(Line("Seleziona un ZIP preparato per la revisione del proprietario, non un archivio qualsiasi. "
            +"Verifichiamo il contenuto locale; nessuna rete, nessun accesso account, nessuna copia/incollaggio o invio."));
        var anchor=nativeCurrent();
        var useNative=new CheckBox{Text="Usa il tree dell'inventario già verificato (un solo ZIP)",AutoSize=true,
            Enabled=anchor is not null,Checked=anchor is not null};
        panel.Controls.Add(useNative);
        var repo=Input("Repository pubblico owner/repository",140);
        var commit=Input("Commit esatto (40 caratteri esadecimali)",40);
        var tree=Input("Tree SHA esatto (40 caratteri esadecimali)",40);
        if(NexusGroup.RepositoryValid(suggestedRepository))repo.Text=suggestedRepository!;
        panel.Controls.Add(Line("Identità pubblica selezionata:"));panel.Controls.Add(repo);panel.Controls.Add(commit);panel.Controls.Add(tree);
        string? archivePath=null,manifestPath=null;
        var archiveStatus=Line("Nessun ZIP selezionato.");
        var manifestStatus=Line("Manifesto indipendente non selezionato.");
        var chooseArchive=Button("Scegli ZIP di revisione");
        var chooseManifest=Button("Scegli manifesto pubblico separato (JSON)");
        panel.Controls.Add(Row(chooseArchive,archiveStatus));panel.Controls.Add(Row(chooseManifest,manifestStatus));
        var info=Line("");panel.Controls.Add(info);
        var consent=new CheckBox{Text="Confermo repository pubblico e commit/tree esatti, solo materiale da rivedere.",AutoSize=true};
        panel.Controls.Add(consent);
        var inspect=Button("Verifica archivio e apri anteprima");
        var status=Line("Nessuna verifica eseguita.");status.AccessibleName="Esito verifica contesto offline";
        panel.Controls.Add(Row(inspect));panel.Controls.Add(status);
        var list=new ListBox{Width=650,Height=170,HorizontalScrollbar=true,IntegralHeight=false,
            SelectionMode=SelectionMode.MultiExtended,AccessibleName="File verificati ed esclusi del contesto"};
        panel.Controls.Add(Line("Per un audit mirato seleziona solo le righe VERIFICATO pertinenti (Ctrl per aggiungerne altre). "
            +"Seleziona un singolo file per leggere l'anteprima. Le esportazioni complete ignorano le righe evidenziate."));
        panel.Controls.Add(list);
        var focusedStatus=Line("Nessuna selezione mirata.");panel.Controls.Add(focusedStatus);
        var preview=new TextBox{Width=650,Height=130,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,
            WordWrap=false,AccessibleName="Anteprima locale file selezionato"};
        panel.Controls.Add(preview);
        var reviewed=new CheckBox{Text="Ho esaminato lo ZIP verificato (nessun invio).",
            AutoSize=true,Enabled=false};panel.Controls.Add(reviewed);
        var export=Button("Esporta in nuova cartella locale");export.Enabled=false;
        var exportTxt=Button("Esporta TXT completi (archivio locale)");exportTxt.Enabled=false;
        var exportFocused=Button("Esporta TXT mirato (audit)");exportFocused.Enabled=false;
        var sharedAudit=Button(forDiscussion?"Usa ZIP per discussione di gruppo":"Caso audit condiviso Gemini / Gru");sharedAudit.Enabled=false;
        var close=Button("Annulla / chiudi");close.Click+=(_,_)=>form.Close();form.CancelButton=close;
        panel.Controls.Add(Row(sharedAudit));
        var discussionTxt=new CheckBox{Text="Discussione con tutti i TXT verificati (allegati manuali, non inviati)",AutoSize=true,Enabled=false};
        if(forDiscussion)panel.Controls.Add(discussionTxt);
        panel.Controls.Add(Row(exportFocused));
        panel.Controls.Add(Row(export,exportTxt,close));
        var openTxt=Button("Apri cartella TXT");openTxt.Enabled=false;
        var copyTxt=Button("Copia istruzioni TXT");copyTxt.Enabled=false;
        panel.Controls.Add(Row(openTxt,copyTxt));
        panel.Controls.Add(Line("Azioni locali esplicite dopo verifica dei TXT: aprire la cartella o copiare solo le istruzioni. Nessun allegato o invio automatico."));
        panel.Controls.Add(Line("Dopo l'esportazione, controlla il contenuto e seleziona manualmente solo import-folder "
            +"nell'interfaccia ufficiale ChatGPT/Gemini, se disponibile per il tuo account. "
            +"Il receipt rimane fuori dalla cartella da importare. Non garantiamo limiti, disponibilità o analisi esterna."));
        panel.Controls.Add(Line("TXT completi: conserva indice e parti insieme come archivio locale (max 1 MB per allegato, 8 parti più indice). "
            +"Un provider può leggere solo l'inizio o ignorare allegati; non presumere una lettura completa nello stesso prompt. "
            +"Per audit usa preferibilmente un TXT mirato: da 1 a 6 file interi selezionati, indice + una parte, max 32768 byte totali. "
            +"Il limite non conta i token e non garantisce lettura: verifica citazioni precise, non solo il caricamento. Controlla i contenuti; nessuna garanzia di assenza di segreti."));
        using var cancelSource=new CancellationTokenSource();
        var token=cancelSource.Token;
        NexusLocalContextArchive? verified=null;
        bool busy=false;
        NexusLocalContextArchive.AuditExportReceipt? lastTxtReceipt=null;
        long handoffRevision=0;
        void InvalidateHandoff() {
            handoffRevision++;
            if(lastTxtReceipt?.FocusPaths is not null)
                status.Text="Lotto mirato precedente non più valido per il passaggio. Ripeti l'esportazione della selezione corrente.";
            lastTxtReceipt=null;openTxt.Enabled=copyTxt.Enabled=false;
            discussionTxt.Checked=discussionTxt.Enabled=false;
        }
        string[] CurrentFocus()=>list.SelectedItems.Cast<FileRow>().Select(x=>x.Entry.Path)
            .OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        bool FocusEligible()=>list.SelectedItems.Count is >=1 and <=NexusLocalContextArchive.FocusedAuditMaxFiles&&
            list.SelectedItems.Cast<FileRow>().All(x=>x.Entry.Selected)&&
            list.SelectedItems.Cast<FileRow>().Sum(x=>(long)x.Entry.Bytes)<=NexusLocalContextArchive.FocusedAuditMaxBytes;
        void UpdateExports() {
            bool available=reviewed.Checked&&consent.Checked&&verified is not null&&!busy;
            export.Enabled=exportTxt.Enabled=sharedAudit.Enabled=available;
            exportFocused.Enabled=available&&FocusEligible();
            focusedStatus.Text=list.SelectedItems.Count==0?"Nessuna selezione mirata.":
                list.SelectedItems.Count+" righe evidenziate · "+
                list.SelectedItems.Cast<FileRow>().Sum(x=>(long)x.Entry.Bytes)+" byte sorgente (indice e intestazioni non inclusi)."+
                (FocusEligible()?" Conferma il lotto prima di esportare.":" Selezione non valida per il lotto mirato.");
        }
        bool ReceiptCurrent(NexusLocalContextArchive.AuditExportReceipt receipt)=>
            verified is not null&&verified.AuditReceiptMatches(receipt,receipt.FocusPaths is null?null:CurrentFocus());
        void UpdateHandoff() {
            openTxt.Enabled=copyTxt.Enabled=lastTxtReceipt is not null&&ReceiptCurrent(lastTxtReceipt)&&
                !busy&&reviewed.Checked&&consent.Checked;
            discussionTxt.Enabled=forDiscussion&&openTxt.Enabled&&lastTxtReceipt?.FocusPaths is null;
        }
        bool Visible()=>!form.IsDisposed&&!form.Disposing&&form.Visible&&!token.IsCancellationRequested;
        bool AnchorStillCurrent(NexusLocalContextArchive.Identity expected) =>
            !useNative.Checked||nativeCurrent()==expected;
        void SyncInputs() {
            if(useNative.Checked&&anchor is not null) {
                repo.Text=anchor.Repository;commit.Text=anchor.Commit;tree.Text=anchor.TreeSha;
                info.Text="Tree acquisito dall'inventario Nexus ancora valido; non deriva dal ZIP. "
                    +"Il receipt ricostruirà il tree completo; se non corrisponde è necessario il manifesto separato.";
            } else {
                info.Text="Ottieni il manifesto Git tree ricorsivo separatamente dal ZIP, dalla fonte pubblica ufficiale "
                    +"per il commit/tree indicato. È un riferimento scelto da te, non una verifica di accesso online. "
                    +"Il solo receipt dentro il ZIP non basta.";
            }
            repo.ReadOnly=tree.ReadOnly=commit.ReadOnly=useNative.Checked;
            chooseManifest.Enabled=!useNative.Checked&&!busy&&verified is null;
        }
        void SelectFile(bool manifest) {
            using var picker=new OpenFileDialog{CheckFileExists=true,Multiselect=false,ValidateNames=true,
                Filter=manifest?"Manifesto JSON|*.json":"Archivio di revisione ZIP|*.zip"};
            if(picker.ShowDialog(form)!=DialogResult.OK)return;
            InvalidateHandoff();
            if(manifest){manifestPath=picker.FileName;manifestStatus.Text=Path.GetFileName(manifestPath);}
            else {archivePath=picker.FileName;archiveStatus.Text=Path.GetFileName(archivePath);}
        }
        chooseArchive.Click+=(_,_)=>SelectFile(false);
        chooseManifest.Click+=(_,_)=>SelectFile(true);
        useNative.CheckedChanged+=(_,_)=>{InvalidateHandoff();SyncInputs();};
        repo.TextChanged+=(_,_)=>InvalidateHandoff();
        commit.TextChanged+=(_,_)=>InvalidateHandoff();
        tree.TextChanged+=(_,_)=>InvalidateHandoff();
        consent.CheckedChanged+=(_,_)=>{InvalidateHandoff();UpdateExports();};
        list.SelectedIndexChanged+=(_,_)=>{
            InvalidateHandoff();preview.Clear();
            if(verified is not null&&list.SelectedItems.Count==1&&list.SelectedItem is FileRow row) {
                preview.Text=row.Entry.Selected?verified.ReadPreview(row.Entry.Path):
                    "Contenuto escluso non disponibile. Motivo dichiarato nel receipt, non prova del suo contenuto.";
            } else if(list.SelectedItems.Count>1)preview.Text="Selezione multipla: l'anteprima si legge un file alla volta.";
            UpdateExports();
        };
        reviewed.CheckedChanged+=(_,_)=>{
            InvalidateHandoff();UpdateExports();
        };
        form.FormClosing+=(_,_)=>{InvalidateHandoff();cancelSource.Cancel();};
        inspect.Click+=async (_,_)=>{
            if(busy||verified is not null)return;
            var id=new NexusLocalContextArchive.Identity(repo.Text.Trim(),commit.Text.Trim(),tree.Text.Trim());
            if(!consent.Checked||archivePath is null||(!useNative.Checked&&manifestPath is null)||
                (useNative.Checked&&(!AnchorStillCurrent(id)||anchor!=id))) {
                status.Text="Conferma identità, ZIP e albero da inventario valido o manifesto indipendente.";return;
            }
            // Freeze precisely the files explicitly chosen by the owner.
            var zip=archivePath;var manifest=manifestPath;bool native=useNative.Checked;
            busy=true;inspect.Enabled=chooseArchive.Enabled=chooseManifest.Enabled=useNative.Enabled=consent.Enabled=false;
            repo.ReadOnly=commit.ReadOnly=tree.ReadOnly=true;
            status.Text="Verifica locale in corso…";
            try {
                var result=await Task.Run(()=>{
                    using var stream=NexusLocalContextArchive.OpenSelectedInput(zip);
                    using var meta=native?null:NexusLocalContextArchive.OpenSelectedInput(manifest!);
                    return NexusLocalContextArchive.Inspect(stream,meta,id,true,native,token);
                },token);
                if(!Visible())return;
                if(native&&!AnchorStillCurrent(id)){status.Text="Inventario scaduto; riapri e conferma.";return;}
                verified=result;
                status.Text=result.Snapshot.Repository+" · commit "+result.Snapshot.Commit+"\nTree "+result.Snapshot.TreeSha+
                    "\n"+result.SelectedCount+" file selezionati verificati · "+result.SelectedBytes+" byte · "+
                    (result.Entries.Count-result.SelectedCount)+" esclusi (contenuti esclusi non verificati qui). "+
                    "Nessun invio o audit esterno dimostrato.";
                foreach(var entry in result.Entries)list.Items.Add(new FileRow(entry));
                reviewed.Enabled=true;
            } catch(NexusLocalContextArchive.Rejected ex) {
                if(Visible())status.Text="Verifica rifiutata: "+ex.Message;
            } catch(OperationCanceledException) {
                if(Visible())status.Text="Verifica annullata.";
            } catch {
                if(Visible())status.Text="Verifica non riuscita. Controlla ZIP, manifesto, formato e file locali.";
            } finally {
                if(Visible()) {
                    busy=false;
                    if(verified is null) {
                        inspect.Enabled=chooseArchive.Enabled=consent.Enabled=true;
                        useNative.Enabled=anchor is not null;SyncInputs();
                    }
                }
            }
        };
        async Task ExportSelected(bool textPack,bool focused=false) {
            if(busy)return;
            InvalidateHandoff();
            long exportRevision=handoffRevision;
            if(verified is null||!reviewed.Checked||!consent.Checked||!AnchorStillCurrent(verified.Snapshot)||
                (focused&&!FocusEligible())) {
                if(Visible())status.Text="Anteprima, selezione o inventario non più valido.";return;
            }
            var paths=focused?CurrentFocus():null;
            bool FocusStillCurrent()=>paths is null||(FocusEligible()&&CurrentFocus().SequenceEqual(paths,StringComparer.Ordinal));
            using var folder=new FolderBrowserDialog{Description="Scegli cartella padre locale NON sincronizzata per la NUOVA cartella di contesto",ShowNewFolderButton=false};
            if(folder.ShowDialog(form)!=DialogResult.OK)return;
            string confirm=paths is not null?"Confermare SOLO questi "+paths.Length+" file interi per l'audit mirato?\n"+
                string.Join("\n",paths)+"\nGli altri file non saranno inclusi. Il limite totale comprende indice e intestazioni; se superato il lotto sarà rifiutato.\n\n":
                textPack?"Creare i TXT completi di tutti i file verificati nello ZIP (non solo le righe evidenziate), per archivio locale? ":
                    "Creare una nuova cartella locale con tutti i file verificati nello ZIP? ";
            if(MessageBox.Show(form,confirm+
                "Non verrà aperto né caricato nulla presso un provider. Non scegliere cartelle sincronizzate: l'app non controlla programmi di sync del PC.","AIVEXUS Nexus",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(exportRevision!=handoffRevision||!reviewed.Checked||!consent.Checked||!AnchorStillCurrent(verified.Snapshot)||
                !FocusStillCurrent()||!Visible())return;
            var exact=verified;string parent=folder.SelectedPath;
            busy=true;reviewed.Enabled=false;UpdateExports();status.Text="Esportazione locale in corso…";
            try {
                NexusLocalContextArchive.AuditExportReceipt? receipt=null;
                string path;
                if(textPack) {
                    receipt=await Task.Run(()=>paths is not null?exact.ExportFocusedAuditPackReceipt(parent,paths,true,true,token):
                        exact.ExportAuditPackReceipt(parent,true,token),token);
                    path=receipt.DirectoryPath;
                } else path=await Task.Run(()=>exact.Export(parent,true,token),token);
                if(!Visible())return;
                bool current=exportRevision==handoffRevision&&reviewed.Checked&&consent.Checked&&AnchorStillCurrent(exact.Snapshot)&&
                    FocusStillCurrent()&&(receipt is null||ReceiptCurrent(receipt));
                if(!current) {
                    status.Text="Esportazione locale terminata per una revisione non più attuale. Azioni disattivate: ripeti l'esportazione.";
                    return;
                }
                if(receipt is not null)lastTxtReceipt=receipt;
                status.Text="Cartella locale pronta: "+path+(paths is not null?
                    "\nSolo "+paths.Length+" file scelti, indice + una parte ("+receipt!.Files.Sum(x=>(long)x.Bytes)+" byte totali). "+
                    "Verifica che il provider citi realmente i file; eventuali fonti non lette vanno segnalate.":
                    textPack?"\nTXT completi per archivio locale. Per audit preferisci un lotto mirato: la lettura di tutti gli allegati non è garantita.":
                    "\nControlla i file e seleziona solo import-folder per un eventuale import manuale.")+
                    " Nessun invio eseguito.";
                MessageBox.Show(form,"Cartella preparata e verificata:\n"+path+"\n\nNon è stato inviato nulla.","AIVEXUS Nexus",MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(NexusLocalContextArchive.Rejected ex) {
                if(Visible())status.Text="Esportazione rifiutata: "+ex.Message+" Non importare eventuali cartelle .incomplete.";
            } catch(OperationCanceledException) {
                if(Visible())status.Text="Esportazione annullata. Non importare eventuali cartelle .incomplete.";
            } catch {
                if(Visible())status.Text="Esportazione non completata. Non importare eventuali cartelle .incomplete.";
            } finally {
                if(Visible()){busy=false;reviewed.Enabled=true;UpdateExports();UpdateHandoff();}
            }
        }
        async Task Handoff(bool copy) {
            var receipt=lastTxtReceipt;
            if(busy||receipt is null||!ReceiptCurrent(receipt)||!reviewed.Checked||!consent.Checked||
                !AnchorStillCurrent(receipt.Identity)||!Visible()) {
                InvalidateHandoff();return;
            }
            busy=true;UpdateHandoff();reviewed.Enabled=false;UpdateExports();
            try {
                await Task.Run(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(receipt,token),token);
                if(!Visible())return;
                if(lastTxtReceipt!=receipt||!ReceiptCurrent(receipt)||!reviewed.Checked||!consent.Checked||!AnchorStillCurrent(receipt.Identity)) {
                    InvalidateHandoff();return;
                }
                if(copy) {
                    Clipboard.SetText(receipt.FocusPaths is not null?
                        "Lotto mirato di "+receipt.FocusPaths.Count+" file. Controlla e allega manualmente context-index.txt e context-part-01.txt. "+
                        "Chiedi percorso/riga/citazione del codice per ogni fonte; indica NON LETTO dove manca. Nessuna garanzia di lettura né invio automatico.":
                        "TXT completi di archivio locale: conserva indice e tutte le parti insieme. Non presumere che il provider legga tutti gli allegati. "+
                        "Per audit, prepara un lotto mirato e verifica le citazioni delle fonti. Nessun invio automatico.");
                    status.Text="Istruzioni copiate negli appunti (nessun contenuto sorgente copiato).";
                } else {
                    if(!OperatingSystem.IsWindows()||HostsElevation.IsElevated()) {
                        status.Text="Apertura cartella non consentita da un processo elevato.";return;
                    }
                    status.Text=NexusLocalContextShell.RequestOpen(receipt,System.Diagnostics.Process.Start);
                }
            } catch {
                if(Visible()) {
                    InvalidateHandoff();
                    status.Text=copy?"Copia non eseguita: verifica dei TXT o appunti non disponibili. Ripeti esportazione.":
                        "Apertura non eseguita: verifica dei TXT o apertura non disponibile. Ripeti esportazione.";
                }
            } finally {
                if(Visible()){busy=false;reviewed.Enabled=true;UpdateExports();UpdateHandoff();}
            }
        }
        openTxt.Click+=async (_,_)=>await Handoff(false);
        copyTxt.Click+=async (_,_)=>await Handoff(true);
        export.Click+=async (_,_)=>await ExportSelected(false);
        exportTxt.Click+=async (_,_)=>await ExportSelected(true);
        exportFocused.Click+=async (_,_)=>await ExportSelected(true,true);
        sharedAudit.Click+=async (_,_)=>{
            if(busy||verified is not {} exact||!reviewed.Checked||!consent.Checked||
                !AnchorStillCurrent(exact.Snapshot)||!Visible())return;
            bool useAttachments=forDiscussion&&discussionTxt.Checked;
            var receipt=useAttachments?lastTxtReceipt:null;
            long revision=handoffRevision;
            if(useAttachments&&(receipt is null||receipt.FocusPaths is not null||!ReceiptCurrent(receipt))) {
                status.Text="TXT completi non più validi. Ripeti esportazione.";return;
            }
            // Attachment scope is separately reviewed and explicitly chosen.
            if(MessageBox.Show(form,useAttachments?
                "Confermare tutti i TXT del solo archivio verificato per gli esatti revisori scelti? "+
                "Controlla contenuto e nominativi; per ogni turno allegherai o confermerai tu nella stessa conversazione. Nessun caricamento o invio automatico.":
                forDiscussion?
                "Confermare lo ZIP per la discussione con gli esatti revisori scelti? Nessun accesso o invio automatico.":
                "Aprire il caso locale in una finestra separata, mantenendo disponibili le schede del browser? "+
                "Gemini e Gru restano etichette locali. Nessun caricamento, incollaggio o invio automatico.",
                "AIVEXUS Nexus",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            bool StillCurrent()=>ReferenceEquals(verified,exact)&&reviewed.Checked&&consent.Checked&&
                AnchorStillCurrent(exact.Snapshot)&&Visible()&&(!useAttachments||
                (discussionTxt.Checked&&revision==handoffRevision&&ReferenceEquals(lastTxtReceipt,receipt)&&ReceiptCurrent(receipt!)));
            if(!StillCurrent())return;
            NexusDiscussionAttachmentScope? attachments=null;
            try {
                if(useAttachments) {
                    busy=true;reviewed.Enabled=false;UpdateExports();UpdateHandoff();
                    status.Text="Verifica locale di tutti i TXT e dell'identità…";
                    attachments=await Task.Run(()=>NexusDiscussionAttachmentScope.TryCreate(exact,receipt!,true,token),token);
                    if(!StillCurrent()||attachments is null) {
                        attachments?.Revoke();
                        if(Visible()){InvalidateHandoff();status.Text="Ricevuta TXT rifiutata o non più attuale. Nessuna discussione con allegati avviata.";}
                        return;
                    }
                }
                sharedSession=NexusSharedAuditSession.Create(exact,true,useNative.Checked?nativeCurrent:null,attachments);
                if(sharedSession is null){attachments?.Revoke();status.Text="Caso non autorizzato: verifica nuovamente lo ZIP.";return;}
                InvalidateHandoff();
                form.Close();
            } catch(OperationCanceledException) {attachments?.Revoke();}
            finally {if(Visible()){busy=false;reviewed.Enabled=true;UpdateExports();UpdateHandoff();}}
        };
        SyncInputs();
        form.ShowDialog(owner);
        return sharedSession;
    }
}
