namespace AdsKill.Windows;

/// Native, in-memory workspace. Receives only browser-assigned tab serials and
/// a callback selecting an existing tab. The explicit GitHub file audit
/// receives only one bounded, validated public API document via the browser.
internal sealed class NexusWorkspaceDialog : Form
{
    private sealed record Member(int Id, string Name) { public override string ToString() => Name; }
    private sealed record Entry(NexusGroup.Message Message, string Caption) { public override string ToString() => Caption; }
    private readonly NexusGroup _group;
    private readonly Func<IReadOnlyList<int>> _live;
    private readonly Func<int, bool> _open;
    private readonly Func<NexusGitHubFile.Source?>? _fileSource;
    private readonly Func<NexusInventorySource?>? _inventorySource;
    private readonly Func<int,NexusSharedAuditRecipient?>? _sharedRecipient;
    internal NexusGitHubFile.Request? RequestedPublicFileLink { get; private set; }
    internal NexusSharedAuditSession? RequestedSharedAuditCase { get; private set; }
    internal NexusDiscussionRequest? RequestedDiscussion { get; private set; }
    private readonly CheckedListBox _tabs = new() { Width = 650, Height = 85, CheckOnClick = true, AccessibleName = "Schede del gruppo" };
    private readonly ListBox _member = VisibleMemberChoice("Scheda partecipante");
    private readonly ComboBox _source = Choice("Fonte indicata da te");
    private readonly ComboBox _recipient = Choice("Destinatario manuale");
    private readonly ComboBox _alias = Choice("Etichetta locale");
    private readonly TextBox _customLabel = new() { Width = 275, MaxLength = 32, PlaceholderText = "Nome locale (max 32)", AccessibleName = "Etichetta personalizzata" };
    private readonly ComboBox _role = Choice("Tipo messaggio");
    private readonly ComboBox _kind = Choice("Formato messaggio");
    private readonly TextBox _repo = new() { Width = 275, MaxLength = 140, PlaceholderText = "owner/repository", AccessibleName = "Repository esatto" };
    private readonly TextBox _text = new() { Width = 650, Height = 78, Multiline = true, MaxLength = 2000, ScrollBars = ScrollBars.Vertical, AccessibleName = "Contenuto inserito da te" };
    private readonly ListBox _timeline = new() { Width = 650, Height = 110, AccessibleName = "Conversazione locale" };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new(650,0), AccessibleName = "Stato Nexus" };
    private readonly Dictionary<NexusGroup.Scope, CheckBox> _scopes = [];
    private (int Member, string Repo)? _loadedScopes;
    private const string Warning = "Solo contenuto scelto da te. Non inserire credenziali o dati privati. Il copia usa gli appunti di sistema: nessun invio o incollaggio automatico.";

    internal NexusWorkspaceDialog(NexusGroup group, Func<IReadOnlyList<int>> live, Func<int,bool> open,
        Func<NexusGitHubFile.Source?>? fileSource = null,Func<NexusInventorySource?>? inventorySource=null,
        Func<int,NexusSharedAuditRecipient?>? sharedRecipient=null)
    {
        _group = group; _live = live; _open = open; _fileSource=fileSource;_inventorySource=inventorySource;
        _sharedRecipient=sharedRecipient;
        Text = "AIVEXUS Nexus"; Width = 735; Height = 760; MinimumSize = new(700,500);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new(12) };
        Controls.Add(panel);
        panel.Controls.Add(Line("Chat locale · account non collegati. Le etichette sono scelte da te, non identità verificate."));
        panel.Controls.Add(Row(ActionButton("Apri Gemini nel browser di sistema", OpenGeminiSystemBrowser)));
        panel.Controls.Add(Line("Percorso provvisorio: accesso e allegati solo manuali nel browser di sistema. Nexus non trasferisce dati o account."));
        panel.Controls.Add(Line("Seleziona fino a 4 schede aperte")); panel.Controls.Add(_tabs);
        panel.Controls.Add(Row(ActionButton("Applica gruppo", ApplyGroup),ActionButton("Svuota gruppo", ClearGroup)));
        panel.Controls.Add(Line("Scheda partecipante · etichetta locale"));
        foreach (var a in Enum.GetValues<NexusGroup.Alias>()) _alias.Items.Add(AliasName(a));
        _alias.SelectedIndex = 0;
        panel.Controls.Add(Line("Seleziona esplicitamente la scheda nella lista, poi configura etichetta o intenti."));
        panel.Controls.Add(_member);
        panel.Controls.Add(Row(_alias,ActionButton("Salva etichetta", LabelMember),ActionButton("Apri scheda", OpenMember)));
        panel.Controls.Add(Row(_customLabel,ActionButton("Salva nome personalizzato", LabelCustomMember)));
        panel.Controls.Add(Line("Il nome è solo locale: non usare indirizzi, credenziali o dati privati."));
        panel.Controls.Add(Line("Permessi repository · promemoria locali, nessun accesso GitHub conferito."));
        panel.Controls.Add(Row(_repo,ActionButton("Leggi intenti locali", LoadIntents)));
        foreach (var scope in Enum.GetValues<NexusGroup.Scope>()) {
            _scopes[scope] = new CheckBox { Text = ScopeName(scope), AutoSize = true, Enabled = false };
        }
        panel.Controls.Add(Row(_scopes.Values.Cast<Control>().ToArray()));
        panel.Controls.Add(Row(ActionButton("Salva intenti in memoria", SaveIntents),ActionButton("Revoca tutto", RevokeIntents)));
        panel.Controls.Add(Row(ActionButton("Audit a due (manuale)", OpenAudit)));
        panel.Controls.Add(Row(ActionButton("Discussione di gruppo · domanda unica",()=>OpenDiscussion(false)),
            ActionButton("Discussione con repository · ZIP",()=>OpenDiscussion(true))));
        if (_fileSource is not null) panel.Controls.Add(Row(ActionButton("Audit file GitHub pubblico", OpenPublicFileAudit)));
        if (_inventorySource is not null) {
            panel.Controls.Add(Line("Inventario pubblico: solo metadati, stessa rete di sistema del browser; nessun invio o accesso privato."));
            panel.Controls.Add(Row(ActionButton("Inventario GitHub pubblico",OpenRepositoryInventory)));
        }
        panel.Controls.Add(Row(ActionButton("Audit multifile · lotto", OpenFileBatch)));
        panel.Controls.Add(Row(ActionButton("Contesto repository offline · ZIP",OpenLocalContextArchive)));
        panel.Controls.Add(Line("Conversazione (max 20 messaggi · solo memoria)"));
        _role.Items.AddRange(["Tu · messaggio", "Evidenza scelta da te", "Risposta esterna non verificata"]);
        _role.SelectedIndex = 0;
        _kind.Items.AddRange(["Testo", "Link HTTPS pubblico"]);
        _kind.SelectedIndex = 0;
        panel.Controls.Add(Row(_role,_source,_kind)); panel.Controls.Add(Line(Warning)); panel.Controls.Add(_text);
        panel.Controls.Add(Row(ActionButton("Aggiungi alla chat", AddMessage),ActionButton("Svuota chat", ClearChat)));
        panel.Controls.Add(_timeline);
        panel.Controls.Add(Row(ActionButton("Leggi messaggio", ReadMessage)));
        panel.Controls.Add(Row(_recipient,ActionButton("Inoltra con anteprima", Forward)));
        panel.Controls.Add(Line("AI Coder · canale non collegato. Nessun invio, lettura o scrittura automatica."));
        panel.Controls.Add(_status);
        var close = ActionButton("Chiudi", Close); CancelButton = close;
        panel.Controls.Add(close);
        _member.SelectedIndexChanged += (_,_) => MemberChanged();
        _repo.TextChanged += (_,_) => ResetScopes();
        _role.SelectedIndexChanged += (_,_) => _source.Enabled = _role.SelectedIndex != 0;
        _source.Enabled = false;
        RefreshGroup();
    }

    private static ComboBox Choice(string label) => new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = label };
    private static ListBox VisibleMemberChoice(string label) => new() {
        Width = 590, Height = 88, IntegralHeight = false, SelectionMode = SelectionMode.One, AccessibleName = label
    };
    private static Label Line(string text) => new() { Text = text, AutoSize = true, MaximumSize = new(650,0), Margin = new(3,8,3,3) };
    private static Button ActionButton(string text, Action action) {
        var b = new Button {Text = text, AutoSize = true}; b.Click += (_,_) => action(); return b;
    }
    private static FlowLayoutPanel Row(params Control[] controls) {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new(660,0), Margin = new(0) };
        row.Controls.AddRange(controls); return row;
    }
    private static string AliasName(NexusGroup.Alias alias) => alias switch {
        NexusGroup.Alias.None => "Nessuna etichetta", NexusGroup.Alias.Dudu => "Dudù",
        NexusGroup.Alias.AiCoder => "AI Coder", NexusGroup.Alias.GitHub => "GitHub",
        NexusGroup.Alias.WhatsApp => "WhatsApp", NexusGroup.Alias.YouTube => "YouTube", _ => alias.ToString()
    };
    private static string ScopeName(NexusGroup.Scope scope) => scope switch {
        NexusGroup.Scope.AuditRead => "Lettura / audit", NexusGroup.Scope.Propose => "Proporre modifiche",
        NexusGroup.Scope.BranchPr => "Branch / PR", _ => "Merge"
    };
    private static string LabelSuffix(NexusGroup.Alias alias, string custom) =>
        custom.Length != 0 ? " · " + custom : alias == NexusGroup.Alias.None ? "" : " · " + AliasName(alias);
    private string NameFor(int id) => "Scheda " + id +
        LabelSuffix(_group.Label(id), _group.CustomLabel(id));
    private int? Selected(ComboBox box) => (box.SelectedItem as Member)?.Id;
    private int? Selected(ListBox box) => (box.SelectedItem as Member)?.Id;
    private void Notice(string message) => _status.Text = message;
    private void OpenGeminiSystemBrowser()
    {
        switch (NexusGeminiSystemBrowser.Open()) {
            case NexusGeminiSystemBrowser.Result.Requested:
                Notice("Apertura di Gemini richiesta al browser di sistema; accesso e allegati restano manuali.");
                break;
            case NexusGeminiSystemBrowser.Result.Elevated:
                Info("Chiudi e riapri ADS Kill senza Esegui come amministratore.");
                break;
            default:
                Info("Impossibile aprire Gemini nel browser di sistema. Apri manualmente https://gemini.google.com/.");
                break;
        }
    }
    private void Info(string text) => MessageBox.Show(this,text,"AIVEXUS Nexus",MessageBoxButtons.OK,MessageBoxIcon.Information);
    private void RefreshGroup()
    {
        var live = _live();
        var ids = _group.Participants(live);
        _tabs.Items.Clear();
        foreach (var id in live) _tabs.Items.Add(new Member(id,NameFor(id)),ids.Contains(id));
        _member.Items.Clear();
        foreach(var id in ids) _member.Items.Add(new Member(id,NameFor(id)));
        _member.SelectedIndex = -1;
        foreach(var box in new[] {_source,_recipient}) {
            box.Items.Clear();
            foreach(var id in ids) box.Items.Add(new Member(id,NameFor(id)));
            box.SelectedIndex = -1;
        }
        MemberChanged();
        RefreshTimeline();
    }
    private void ApplyGroup()
    {
        var chosen = _tabs.CheckedItems.Cast<Member>().Select(m=>m.Id).ToArray();
        if (!_group.Select(chosen,_live())) { Info("Massimo 4 schede aperte. Riprova."); return; }
        RefreshGroup(); Notice("Gruppo locale aggiornato.");
    }
    private void ClearGroup()
    {
        if (MessageBox.Show(this,"Svuotare gruppo e messaggi locali?","AIVEXUS Nexus",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _group.Clear(); _text.Clear(); _repo.Clear(); _customLabel.Clear(); RefreshGroup(); Notice("Gruppo svuotato.");
    }
    private void LabelMember()
    {
        if (Selected(_member) is not int id || _alias.SelectedIndex < 0 ||
            !_group.SetLabel(id,(NexusGroup.Alias)_alias.SelectedIndex,_live())) { Info("Scegli una scheda del gruppo."); return; }
        RefreshGroup(); Notice("Etichetta locale salvata; identità non verificata.");
    }
    private void LabelCustomMember()
    {
        if (Selected(_member) is not int id || !_group.SetCustomLabel(id,_customLabel.Text,_live())) {
            Info("Scegli una scheda e un nome locale valido (max 32, senza URL, email, credenziali o caratteri di controllo).");
            return;
        }
        RefreshGroup(); Notice("Nome locale salvato; identità non verificata.");
    }
    private void MemberChanged()
    {
        ResetScopes();
        var id = Selected(_member);
        _customLabel.Text = id is int member ? _group.CustomLabel(member) : "";
        _alias.SelectedIndex = id is int tab ? (int)_group.Label(tab) : 0;
    }
    private void OpenMember()
    {
        if (Selected(_member) is not int id || !_group.Participants(_live()).Contains(id) || !_open(id)) {
            Info("Scegli una scheda ancora aperta."); return;
        }
        Close();
    }
    private void ResetScopes()
    {
        _loadedScopes = null;
        foreach(var check in _scopes.Values) { check.Checked = false; check.Enabled = false; }
    }
    private bool ReadIntentTarget(out int member,out string repo)
    {
        member = Selected(_member) ?? 0; repo = _repo.Text.Trim();
        return _group.Participants(_live()).Contains(member) && NexusGroup.RepositoryValid(repo);
    }
    private void LoadIntents()
    {
        ResetScopes();
        if (!ReadIntentTarget(out var member,out var repo)) { Info("Scegli scheda e repository esatto owner/repository."); return; }
        _loadedScopes = (member,repo.ToLowerInvariant());
        foreach(var (scope,check) in _scopes) { check.Checked = _group.HasIntent(member,repo,scope,_live()); check.Enabled = true; }
        Notice("Solo intenzioni locali; nessun grant GitHub.");
    }
    private void SaveIntents()
    {
        if (!ReadIntentTarget(out var member,out var repo) ||
            _loadedScopes != (member,repo.ToLowerInvariant())) { Info("Prima leggi gli intenti per questa scheda e repository."); return; }
        if (!_group.ReplaceIntents(member,repo,_scopes.Where(p=>p.Value.Checked).Select(p=>p.Key),_live())) { Info("Limite locale o scheda assente."); return; }
        Notice("Intenzioni salvate solo in memoria.");
    }
    private static string AuditMemberName(NexusGroup.AuditMember member) =>
        "Scheda " + member.Serial + LabelSuffix(member.Label, member.CustomLabel);

    // Keep an invalid over-limit paste invalid, rather than silently truncating
    // into an admissible packet. This is intentionally one character over the
    // model limit; nothing is retrieved from the clipboard or browser.
    private static TextBox AuditInput(string name, int maximum, bool multiline = false) => new() {
        Width = 620, Height = multiline ? 125 : 28, Multiline = multiline,
        ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
        MaxLength = maximum + 1, AccessibleName = name, PlaceholderText = name
    };
    private static Label AuditLine(string text) => new() {
        Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new(620,0), Margin = new(3,8,3,3)
    };
    // Not a selectable text control: the one application clipboard route is the
    // checked, explicitly confirmed CopyBrief action below.
    private static Panel AuditDisplay(string text, int height = 145)
    {
        var display = new Panel { Width = 620, Height = height, AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
        var label = AuditLine(text); label.MaximumSize = new(590,0); label.Location = new(5,5);
        display.Controls.Add(label);
        return display;
    }
    // Clear only controls owned by this transient audit window. This does not
    // touch the system clipboard or read any browser state.
    private static void ClearAuditText(Control control)
    {
        if (control is Label or TextBox) control.Text = "";
        foreach (Control child in control.Controls) ClearAuditText(child);
    }
    private static FlowLayoutPanel AuditPanel(Form dialog)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new(12) };
        dialog.Controls.Add(panel);
        return panel;
    }
    private static Form AuditWindow(string title, int height = 640) => new() {
        Text = title, Width = 705, Height = height, MinimumSize = new(675,420),
        StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false
    };
    private NexusSharedAuditSession? ReviewLocalArchive(bool forDiscussion) {
        var group=_group;var live=_live;var sharedRecipient=_sharedRecipient;
        var anchor=group.PrepareIndexedBrowsePage(0,null,0,live());
        var recipient=anchor is null?null:sharedRecipient?.Invoke(anchor.Ticket.Recipient);
        // Retain the exact ticket and recipient container/origin epoch, not
        // the modal workspace. Normal unrelated tab switches are harmless;
        // replacing the recipient tab or changing its origin is not.
        NexusLocalContextArchive.Identity? CurrentAnchor() {
            if(anchor is null||recipient is null||
                !recipient.Matches(sharedRecipient?.Invoke(anchor.Ticket.Recipient)))return null;
            var summary=group.PrepareIndexedInventorySummary(anchor.Ticket,live());
            return summary is null?null:new(summary.Repository,summary.Commit,summary.TreeSha);
        }
        return NexusLocalContextDialog.Open(this,CurrentAnchor,_repo.Text,forDiscussion);
    }
    private void OpenLocalContextArchive() {
        if(ReviewLocalArchive(false) is {} session) {
            RequestedSharedAuditCase=session;
            Close();
        }
    }
    private void OpenDiscussion(bool repository) {
        var group=_group;var live=_live;var source=_sharedRecipient;var open=_open;
        var ids=group.Participants(live()).ToArray();
        if(ids.Length<NexusDiscussionCase.MinReviewers||source is null) {
            Info("Apri e seleziona almeno due schede ordinarie del gruppo prima di iniziare.");return;
        }
        int[] selected=[];
        using(var setup=AuditWindow("Scegli revisori per la discussione",430)) {
            var panel=AuditPanel(setup);
            panel.Controls.Add(AuditLine("Seleziona da 2 a 4 revisori, non la scheda GitHub usata come fonte. "+
                "Apri prima i loro siti; nessuna identità/account è collegata."));
            var reviewers=new CheckedListBox{Width=620,Height=125,CheckOnClick=true,AccessibleName="Revisori scelti per la discussione"};
            foreach(var id in ids)reviewers.Items.Add(new Member(id,NameFor(id)));
            panel.Controls.Add(reviewers);
            panel.Controls.Add(Row(ActionButton("Conferma revisori",()=>{
                selected=reviewers.CheckedItems.Cast<Member>().Select(member=>member.Id).ToArray();
                if(selected.Length is <NexusDiscussionCase.MinReviewers or >NexusDiscussionCase.MaxReviewers) {
                    MessageBox.Show(setup,"Scegli da 2 a 4 revisori.", "AIVEXUS Nexus",
                        MessageBoxButtons.OK,MessageBoxIcon.Information);return;
                }
                setup.DialogResult=DialogResult.OK;
            }),ActionButton("Annulla",setup.Close)));
            if(setup.ShowDialog(this)!=DialogResult.OK)return;
        }
        var members=selected.Select(id=>new NexusDiscussionRequest.Member(id,NameFor(id))).ToArray();
        var bindings=selected.Select(id=>source(id)).ToArray();
        var labels=selected.Select(id=>(group.Label(id),group.CustomLabel(id))).ToArray();
        if(bindings.Any(binding=>binding is null)){Info("Usa solo schede ordinarie ancora aperte.");return;}
        NexusSharedAuditSession? context=null;
        if(repository) {
            context=ReviewLocalArchive(true);
            if(context is null)return;
            if(selected.Any(id=>!group.HasIntent(id,context.Archive.Snapshot.Repository,NexusGroup.Scope.AuditRead,live()))) {
                context.Revoke();
                Info("Abilita esplicitamente Lettura / audit per ciascun revisore sul repository esatto, poi verifica lo ZIP. Sono intenti locali, non grant GitHub.");return;
            }
        }
        bool CurrentScope() {
            var current=live();
            var active=group.Participants(current);
            return selected.Select((id,i)=>(id,i)).All(item=>active.Contains(item.id)&&
                bindings[item.i]!.Matches(source(item.id))&&
                (group.Label(item.id),group.CustomLabel(item.id))==labels[item.i]&&
                (context is null||group.HasIntent(item.id,context.Archive.Snapshot.Repository,NexusGroup.Scope.AuditRead,current)));
        }
        var request=new NexusDiscussionRequest(members,context,CurrentScope,open);
        if(!request.Current()){request.Revoke();Info("Il gruppo o il contesto è cambiato. Nessuna discussione aperta.");return;}
        RequestedDiscussion=request;Close();
    }
    private void OpenRepositoryInventory() {
        var source=_inventorySource?.Invoke();
        if(source is null||!source.Current()) {
            Info("Apri una scheda normale inizializzata del browser. Non usare una scheda audit o privata.");return;
        }
        if(_group.HasFileBatch(_live())||_group.PrepareIndexedBrowsePage(0,null,0,_live()) is not null) {
            Info("Apri Audit multifile per continuare il lotto o svuotare esplicitamente l'inventario già presente.");return;
        }
        var participants=_group.Participants(_live());
        if(!participants.Contains(source.Tab)||participants.Count<2) {
            Info("Includi nel gruppo la scheda normale attiva e un destinatario distinto. Abilita Lettura/audit per il repository esatto sul destinatario.");return;
        }
        using var dialog=AuditWindow("Inventario GitHub pubblico · solo metadati",690);
        var panel=AuditPanel(dialog);
        panel.Controls.Add(AuditLine("Fonte locale: "+NameFor(source.Tab)+". Tre documenti API esatti: repository pubblico, commit immutabile, albero. Nessun contenuto di file letto; repository privati e risposte non verificabili vengono rifiutati."));
        var repo=AuditInput("owner/repository pubblico",140);
        if(NexusGroup.RepositoryValid(_repo.Text))repo.Text=_repo.Text;
        var commit=AuditInput("Commit esatto (40 caratteri esadecimali)",40);
        var recipient=VisibleMemberChoice("Destinatario inventario locale");
        foreach(var id in participants.Where(id=>id!=source.Tab))recipient.Items.Add(new Member(id,NameFor(id)));
        recipient.SelectedIndex=-1;
        panel.Controls.Add(repo);panel.Controls.Add(commit);
        panel.Controls.Add(AuditLine("Scegli un destinatario distinto con intento Lettura/audit per questo repository. L'etichetta non è una identità verificata."));
        panel.Controls.Add(recipient);
        var consent=new CheckBox{Text="Confermo repository pubblico e commit esatto; nessun dato privato.",AutoSize=true};
        var network=new CheckBox{Text="Confermo la rete di sistema del browser normale, non una richiesta Tor o privata.",AutoSize=true};
        panel.Controls.Add(consent);panel.Controls.Add(network);
        panel.Controls.Add(AuditLine("La lettura usa l'ambiente WebView2 esistente con eventuale proxy di sistema, profilo InPrivate isolato. Non verifica anonimato o Tor: se richiedi Tor o un contesto privato, annulla. Nessun login, copia o invio."));
        var status=AuditLine("Nessuna lettura effettuata.");status.AccessibleName="Esito inventario pubblico";panel.Controls.Add(status);
        var start=new Button{Text="Conferma ricerca metadati pubblici",AutoSize=true};
        var open=new Button{Text="Apri inventario locale",AutoSize=true,Enabled=false};
        panel.Controls.Add(Row(start,open,ActionButton("Annulla / chiudi",dialog.Close)));
        using var ownerCancel=new CancellationTokenSource();
        dialog.FormClosing+=(_,_)=>{try{ownerCancel.Cancel();}catch(AggregateException){}};
        NexusGroup.RepositoryIndexTicket? attached=null;
        bool started=false,openPicker=false;
        bool VisibleCurrent()=>!IsDisposed&&!Disposing&&!dialog.IsDisposed&&!dialog.Disposing&&dialog.Visible;
        start.Click+=async (_,_)=>{
            if(started||!consent.Checked||!network.Checked||Selected(recipient) is not int target||
                !source.Current()||!VisibleCurrent()||
                _group.PrepareRepositoryIndex(source.Tab,target,repo.Text,commit.Text.ToLowerInvariant(),true,_live()) is not { } ticket) {
                status.Text="Verifica repository pubblico, commit completo, consenso e destinatario con intento Lettura/audit.";return;
            }
            started=true;start.Enabled=false;repo.Enabled=false;commit.Enabled=false;recipient.Enabled=false;consent.Enabled=false;network.Enabled=false;
            status.Text="Lettura autorizzata dei soli metadati…";
            NexusGroup.RepositoryIndexSummary? summary=null;
            try {summary=await source.ReadAndAttach(ticket,network.Checked,ownerCancel.Token);} catch {}
            if(!VisibleCurrent()||ownerCancel.IsCancellationRequested||!source.Current()) {
                if(summary is not null)_group.RollbackRepositoryIndex(ticket);
                _group.CancelRepositoryIndex(ticket);return;
            }
            if(summary is null||_group.PrepareIndexedInventorySummary(ticket,_live())!=summary) {
                if(summary is not null)_group.RollbackRepositoryIndex(ticket);
                _group.CancelRepositoryIndex(ticket);
                status.Text="Inventario non disponibile, annullato o non verificabile. Nessun contenuto letto o inviato. Chiudi e riprova esplicitamente.";return;
            }
            attached=ticket;
            status.Text=summary.Repository+" · commit "+summary.Commit+"\nTree "+summary.TreeSha+
                "\n"+summary.Eligible+" candidati eleggibili; "+summary.Directories+" cartelle; esclusi (solo conteggi) "+
                summary.ExcludedType+"/"+summary.ExcludedPath+"/"+summary.ExcludedSize+
                ". Zero contenuti letti. Nessun invio o analisi esterna dimostrata.";
            open.Enabled=true;
        };
        open.Click+=(_,_)=>{
            if(attached is null||_group.PrepareIndexedInventorySummary(attached,_live()) is null) {
                status.Text="Inventario scaduto.";return;
            }
            openPicker=true;dialog.DialogResult=DialogResult.OK;
        };
        dialog.ShowDialog(this);ClearAuditText(panel);
        if(openPicker&&attached is not null&&_group.PrepareIndexedInventorySummary(attached,_live()) is not null)
            OpenFileBatch();
    }

    private void PreparePublicFileLink() {
        using var setup=AuditWindow("Apri un file GitHub pubblico · riferimento esatto",460);
        var panel=AuditPanel(setup);
        panel.Controls.Add(AuditLine("Prepara il link ufficiale a un solo file pubblico (max 8 KiB). Prepara una nuova scheda pubblica isolata senza login, oppure copia il riferimento. Nessuna navigazione automatica: prima conferma il file e il destinatario in Nexus. Non usare repo private, credenziali o dati sensibili."));
        var repo=AuditInput("owner/repository",140); var commit=AuditInput("Commit 40 caratteri esadecimali",40);
        var path=AuditInput("Percorso esatto del file",400);
        panel.Controls.Add(repo);panel.Controls.Add(commit);panel.Controls.Add(path);
        panel.Controls.Add(Row(ActionButton("Prepara anteprima link",()=>{
            var url="https://api.github.com/repos/"+repo.Text+"/contents/"+path.Text+"?ref="+commit.Text.ToLowerInvariant();
            if (NexusGitHubFile.ParseApi(url) is not { } request) {MessageBox.Show(setup,"Riferimento non valido o percorso escluso.");return;}
            using var preview=AuditWindow("Link da aprire nella scheda GitHub",330);
            var body=AuditPanel(preview);body.Controls.Add(AuditDisplay(url,90));
            body.Controls.Add(AuditLine("Apri prepara una scheda dedicata InPrivate senza navigare. Includila nel gruppo, poi conferma il file e il destinatario autorizzato. Le schede normali non cambiano."));
            body.Controls.Add(Row(ActionButton("Apri scheda pubblica isolata",()=>preview.DialogResult=DialogResult.Yes),
                ActionButton("Conferma copia link",()=>preview.DialogResult=DialogResult.OK),ActionButton("Annulla",preview.Close)));
            var result=preview.ShowDialog(setup);ClearAuditText(body);
            if (result==DialogResult.Yes) { RequestedPublicFileLink=request;setup.DialogResult=DialogResult.Yes;return; }
            if (result!=DialogResult.OK) return;
            try {Clipboard.SetText(url);} catch {MessageBox.Show(setup,"Appunti non disponibili.");return;}
            setup.DialogResult=DialogResult.OK;
        }),ActionButton("Annulla",setup.Close)));
        var chosen=setup.ShowDialog(this);
        if (chosen==DialogResult.Yes) {DialogResult=DialogResult.OK;return;}
        if (chosen==DialogResult.OK) { Notice("Link copiato come riferimento. Per leggere con Nexus, apri la scheda pubblica isolata."); Close(); }
    }

    private void OpenPublicFileAudit() {
        var source=_fileSource?.Invoke();
        if (source is null) {PreparePublicFileLink();return;}
        var recipients=_group.Participants(_live()).Where(id=>id!=source.Tab &&
            _group.HasIntent(id,source.Request.Repository,NexusGroup.Scope.AuditRead,_live())).ToArray();
        if (!_group.Participants(_live()).Contains(source.Tab) || recipients.Length==0) {
            Info("Includi nel gruppo la scheda GitHub attiva e un destinatario distinto. Abilita Lettura/audit per il repository esatto sul destinatario.");return;
        }
        if (!source.CanCapture()) {Info("Questa scheda audit è già stata utilizzata. Chiudila per un nuovo tentativo esplicito.");return;}
        using var dialog=AuditWindow("Audit file GitHub · un solo destinatario",660);
        var panel=AuditPanel(dialog);
        panel.Controls.Add(AuditLine("File richiesto: "+source.Request.Repository+" · "+source.Request.Commit+" · "+source.Request.Path));
        panel.Controls.Add(AuditLine("Fonte: "+NameFor(source.Tab)+" · riferimento API HTTPS nella scheda InPrivate isolata. Le identità locali non sono verificate."));
        var recipient=VisibleMemberChoice("Destinatario audit");foreach(var id in recipients)recipient.Items.Add(new Member(id,NameFor(id)));
        recipient.SelectedIndex=-1;
        panel.Controls.Add(AuditLine("Seleziona esplicitamente il destinatario autorizzato dalla lista. Nessuna selezione automatica."));
        panel.Controls.Add(recipient);
        var consent=new CheckBox{Text="Confermo: repository e file pubblici, nessuna credenziale o dato privato.",AutoSize=true};
        panel.Controls.Add(consent);
        var retain=new CheckBox{Text="Prepara aggiunta al lotto (solo memoria; stesso destinatario e commit).",AutoSize=true};
        panel.Controls.Add(retain);
        var status=AuditLine("Solo dopo il consenso apriremo una volta il riferimento esatto e leggeremo la relativa risposta JSON. Lunghezza piccola verificabile, nessuna compressione, nessuna richiesta aggiuntiva.");
        status.AccessibleName="Esito lettura file pubblico";panel.Controls.Add(status);
        var capture=new Button{Text="Leggi questo file (max 8 KiB)",AutoSize=true};
        panel.Controls.Add(Row(capture,ActionButton("Annulla",dialog.Close)));
        bool reading=false;
        using var ownerCancel=new CancellationTokenSource();
        dialog.FormClosed+=(_,_)=>ownerCancel.Cancel();
        capture.Click+=async (_,_)=>{
            if (reading || !consent.Checked || Selected(recipient) is not int target || !source.Current() ||
                _group.PrepareFileAudit(source.Tab,target,source.Request,_live()) is not { } ticket) {
                status.Text="Conferma il file pubblico e seleziona un destinatario autorizzato; verifica la scheda.";return;
            }
            var batchMode=retain.Checked;
            if (batchMode) {
                if (!_group.FileBatchMatches(target,source.Request.Repository,source.Request.Commit,_live()) &&
                    !_group.BeginFileBatch(target,source.Request.Repository,source.Request.Commit,true,_live())) {
                    status.Text="Un altro lotto è attivo. Apri Audit multifile per copiarlo o chiuderlo.";return;
                }
                if (!_group.PlannedRetentionAllowed(target,source.Request,_live())) {
                    status.Text="Il file non è in attesa nel piano selezionato. Nessuna lettura.";return;
                }
                // Obtain a fresh ticket bound to this exact batch before capture.
                if (_group.PrepareFileAudit(source.Tab,target,source.Request,_live()) is not { } batchTicket) {
                    status.Text="Impossibile preparare il lotto per questo file.";return;
                }
                ticket=batchTicket;
            }
            reading=true;capture.Enabled=false;recipient.Enabled=false;consent.Enabled=false;retain.Enabled=false;
            status.Text="Caricamento autorizzato del file pubblico…";
            bool Current()=>!IsDisposed && !dialog.IsDisposed && !dialog.Disposing && dialog.Visible && source.Current() && _group.FileAuditCurrent(ticket,_live());
            NexusGitHubFile.ReadOutcome outcome=new(NexusGitHubFile.ReadStage.ReadError);
            try {if(Current())outcome=await source.Capture(Current,ownerCancel.Token);} catch { }
            if (!Current()) {if(!dialog.IsDisposed)status.Text="Audit scaduto, annullato o autorizzazione cambiata.";return;}
            if (outcome.Stage!=NexusGitHubFile.ReadStage.Content) {
                status.Text=NexusGitHubFile.ReadFailureMessage(outcome.Stage,outcome.Failure);return;
            }
            if (!source.CompletedCurrent()) {status.Text="Documento pubblico non verificato; nessuna copia.";return;}
            if (NexusGitHubFile.ParseEvidence(source.Request,outcome.Json) is not { } evidence) {
                status.Text=NexusGitHubFile.ReadFailureMessage(NexusGitHubFile.ReadStage.PayloadRejected);return;
            }
            outcome=new(NexusGitHubFile.ReadStage.Content);
            using var preview=AuditWindow("Anteprima file → "+NameFor(target),680);
            var body=AuditPanel(preview);
            body.Controls.Add(AuditLine(Warning));
            body.Controls.Add(AuditLine("Controlla tutto il testo prima di copiarlo. Identità del blob verificata contro la risposta, non firma indipendente. Nessun invio automatico."));
            var packet=NexusGitHubFile.Packet(evidence);body.Controls.Add(AuditDisplay(packet,410));
            var copy=ActionButton("Conferma copia per "+NameFor(target),()=>preview.DialogResult=DialogResult.OK);
            if (batchMode) body.Controls.Add(AuditLine("Il lotto resta in memoria dopo la chiusura della fonte. Conferma esplicitamente l'aggiunta; nessuna copia o invio."));
            if (batchMode) body.Controls.Add(Row(ActionButton("Conferma aggiunta al lotto",()=>preview.DialogResult=DialogResult.Yes)));
            body.Controls.Add(Row(copy,ActionButton("Annulla",preview.Close)));
            bool PreviewCurrent()=>Current() && source.CompletedCurrent();
            preview.Activated+=(_,_)=>{if(!PreviewCurrent()){ClearAuditText(body);preview.Close();}};
            var confirmed=preview.ShowDialog(dialog);ClearAuditText(body);
            if (confirmed==DialogResult.Yes && batchMode) {
                if (!PreviewCurrent() || !_group.AppendVerifiedFileBatch(ticket,evidence,true,_live())) {
                    status.Text="Lotto scaduto, pieno o file già presente. Nessuna copia.";return;
                }
                Notice("File aggiunto al lotto in memoria. Apri Audit multifile per l'anteprima completa.");
                dialog.DialogResult=DialogResult.OK;return;
            }
            if(confirmed!=DialogResult.OK || !PreviewCurrent()) {status.Text="Nessuna copia.";return;}
            try {Clipboard.SetText(packet);} catch {status.Text="Appunti non disponibili; nessuna copia.";return;}
            Notice("File copiato per "+NameFor(target)+". Incolla e invia tu nella scheda o nel browser di sistema già autenticato. Nessun invio effettivo verificato.");
            dialog.DialogResult=DialogResult.OK;
        };
        dialog.ShowDialog(this);
    }

    private bool PrepareNewFileBatchPlan(Form owner) {
        using var setup=AuditWindow("Piano file GitHub pubblici · scelta manuale",610);
        var panel=AuditPanel(setup);
        panel.Controls.Add(AuditLine("Seleziona fino a sei percorsi esatti dello stesso repository pubblico e commit. Non inserire dati privati. Il piano non legge file e non certifica la copertura del repository."));
        var recipient=Choice("Destinatario piano");foreach(var id in _group.Participants(_live())) recipient.Items.Add(new Member(id,NameFor(id)));
        var repo=AuditInput("Repository esatto del piano",140);
        var commit=AuditInput("Commit esatto del piano (40 caratteri)",40);
        var paths=AuditInput("Percorsi esatti del piano, uno per riga",NexusGroup.MaxPlannedPathsChars,true);
        panel.Controls.Add(recipient);panel.Controls.Add(repo);panel.Controls.Add(commit);panel.Controls.Add(paths);
        var status=AuditLine("");panel.Controls.Add(status);
        panel.Controls.Add(Row(ActionButton("Prepara anteprima piano",()=>{
            if (Selected(recipient) is not int target ||
                _group.PrepareFileBatchPlanSelection(target,repo.Text,commit.Text,paths.Text,_live()) is not { } selection ||
                NexusGroup.ParsePlannedFileRequests(selection.Repository,selection.Commit,selection.RawPaths) is not { } requests) {
                status.Text="Riferimento o destinatario non valido, piano già attivo, percorsi duplicati o esclusi.";return;
            }
            using var confirm=AuditWindow("Anteprima piano · nessuna lettura",530);
            var contents=AuditPanel(confirm);
            contents.Controls.Add(AuditLine("Destinatario locale non verificato: "+NameFor(target)));
            contents.Controls.Add(AuditDisplay("Repository: "+selection.Repository+"\nCommit: "+selection.Commit+"\n"+
                string.Join("\n",requests.Select(request=>request.Path+" · non letto, non verificato")),220));
            contents.Controls.Add(AuditLine("Conferma solo per repository e file pubblici, senza credenziali o dati privati. Questo non apre schede, non legge file e non copia nulla."));
            contents.Controls.Add(Row(ActionButton("Confermo piano pubblico",()=>confirm.DialogResult=DialogResult.OK),ActionButton("Annulla",confirm.Close)));
            var decision=confirm.ShowDialog(setup);ClearAuditText(contents);
            if (decision!=DialogResult.OK) {_group.CancelFileBatchPlanSelection(selection);return;}
            if (!_group.BeginPlannedFileBatch(selection,true,_live())) {
                _group.CancelFileBatchPlanSelection(selection);
                status.Text="Piano non più autorizzato; nessun dato letto.";return;
            }
            setup.DialogResult=DialogResult.OK;
        }),ActionButton("Annulla",setup.Close)));
        var result=setup.ShowDialog(owner);ClearAuditText(panel);
        return result==DialogResult.OK;
    }

    private sealed record InventoryFolderChoice(string? Key,string Caption) {
        public override string ToString()=>Caption;
    }
    private sealed record InventoryFileChoice(NexusGitHubTreeIndex.Entry Entry) {
        public override string ToString()=>Entry.Path+" · "+Entry.Bytes+" byte · solo metadati";
    }
    // Local picker is reachable only after an authorized native receipt is
    // attached. It cannot initiate a metadata/file request or open Edge.
    private bool PrepareIndexedFileBatchPlan(Form owner,NexusGroup.IndexedBrowsePage initial)
    {
        using var picker=AuditWindow("Scegli file dall'inventario verificato",740);
        var panel=AuditPanel(picker);
        var chosen=new SortedSet<string>(StringComparer.Ordinal);
        int groupOffset=0,fileOffset=0;string? folder=null;bool refreshing=false;
        var page=initial;bool alive=true;
        var summary=AuditLine("");panel.Controls.Add(summary);
        var folders=Choice("Gruppi lessicali di percorsi eleggibili");folders.Width=620;panel.Controls.Add(folders);
        var groupStatus=AuditLine("");panel.Controls.Add(groupStatus);
        var files=new ListBox {Width=620,Height=130,HorizontalScrollbar=true,IntegralHeight=false,
            SelectionMode=SelectionMode.MultiExtended,AccessibleName="Percorsi eleggibili in attesa"};
        var fileStatus=AuditLine("");
        var selected=new ListBox {Width=620,Height=95,HorizontalScrollbar=true,IntegralHeight=false,
            SelectionMode=SelectionMode.MultiExtended,AccessibleName="Percorsi scelti da te"};
        var pickedStatus=AuditLine("");
        bool Current()=>!IsDisposed&&!picker.IsDisposed&&!picker.Disposing&&picker.Visible&&
            _group.PrepareIndexedBrowsePage(groupOffset,folder,fileOffset,_live()) is { } current &&
            ReferenceEquals(current.Ticket,initial.Ticket);
        void SelectedRefresh() {
            selected.Items.Clear();selected.Items.AddRange(chosen.Cast<object>().ToArray());
            pickedStatus.Text="File scelti da te: "+chosen.Count+"/"+NexusGroup.MaxFileBatchFiles;
        }
        void ClearPicker() {
            refreshing=true;chosen.Clear();
            if(picker.IsDisposed)return;
            files.Items.Clear();selected.Items.Clear();folders.Items.Clear();ClearAuditText(panel);
        }
        void Refresh() {
            if (_group.PrepareIndexedBrowsePage(groupOffset,folder,fileOffset,_live()) is not { } current ||
                !ReferenceEquals(current.Ticket,initial.Ticket)) {alive=false;ClearPicker();picker.Close();return;}
            page=current;refreshing=true;
            var m=page.Summary;
            summary.Text=m.Repository+" · commit "+m.Commit+"\nTree "+m.TreeSha+
                "\n"+m.Eligible+" candidati eleggibili, "+m.Directories+" cartelle; esclusi (solo conteggi) "+
                m.ExcludedType+"/"+m.ExcludedPath+"/"+m.ExcludedSize+
                ". Contenuti verificati localmente nei lotti conclusi: "+m.LocallyVerified+
                "; lotti copiati localmente: "+m.ClipboardCompletedBatches+
                "; invii dichiarati da te: "+m.OwnerDeclaredCompletedBatches+
                ". Nessuna analisi esterna dimostrata.";
            folders.Items.Clear();folders.Items.Add(new InventoryFolderChoice(null,"Tutti i candidati"));
            foreach(var group in page.Groups) folders.Items.Add(new InventoryFolderChoice(group.TopLevel,
                (group.TopLevel==""?"(radice)":group.TopLevel+"/")+" · "+group.Pending+"/"+group.Eligible+" in attesa"));
            var index=folders.Items.Cast<InventoryFolderChoice>().ToList().FindIndex(item=>item.Key==folder);
            folders.SelectedIndex=Math.Max(0,index);
            groupStatus.Text="Gruppi di nomi di percorsi (non funzioni lette): "+(page.GroupCount==0?0:page.GroupOffset+1)+
                "-"+(page.GroupOffset+page.Groups.Count)+" / "+page.GroupCount;
            files.Items.Clear();files.Items.AddRange(page.Files.Select(entry=>(object)new InventoryFileChoice(entry)).ToArray());
            fileStatus.Text="File in attesa: "+(page.FileCount==0?0:page.FileOffset+1)+
                "-"+(page.FileOffset+page.Files.Count)+" / "+page.FileCount;
            refreshing=false;SelectedRefresh();
        }
        folders.SelectedIndexChanged+=(_,_)=>{
            if(refreshing||folders.SelectedItem is not InventoryFolderChoice choice)return;
            folder=choice.Key;fileOffset=0;Refresh();
        };
        panel.Controls.Add(Row(ActionButton("Gruppi precedenti",()=>{if(groupOffset>0){
            groupOffset-=NexusGroup.IndexedBrowsePageSize;folder=null;fileOffset=0;Refresh();}}),
            ActionButton("Gruppi successivi",()=>{if(groupOffset+NexusGroup.IndexedBrowsePageSize<page.GroupCount){
                groupOffset+=NexusGroup.IndexedBrowsePageSize;folder=null;fileOffset=0;Refresh();}})));
        panel.Controls.Add(files);panel.Controls.Add(fileStatus);
        panel.Controls.Add(Row(ActionButton("File precedenti",()=>{if(fileOffset>0){
            fileOffset-=NexusGroup.IndexedBrowsePageSize;Refresh();}}),
            ActionButton("File successivi",()=>{if(fileOffset+NexusGroup.IndexedBrowsePageSize<page.FileCount){
                fileOffset+=NexusGroup.IndexedBrowsePageSize;Refresh();}}),
            ActionButton("Aggiungi i file scelti",()=>{
                if(!Current()){ClearPicker();picker.Close();return;}
                var addition=files.SelectedItems.Cast<InventoryFileChoice>().Select(item=>item.Entry.Path).ToArray();
                if(chosen.Union(addition).Count()>NexusGroup.MaxFileBatchFiles) {Info("Massimo 6 file per lotto.");return;}
                chosen.UnionWith(addition);SelectedRefresh();
            })));
        panel.Controls.Add(pickedStatus);panel.Controls.Add(selected);
        panel.Controls.Add(Row(ActionButton("Rimuovi selezionati",()=>{
            if(!Current()){ClearPicker();picker.Close();return;}
            foreach(var path in selected.SelectedItems.Cast<string>().ToArray())chosen.Remove(path);
            SelectedRefresh();
        })));
        bool started=false;
        panel.Controls.Add(Row(ActionButton("Anteprima contesto e piano",()=>{
            if(!Current()){ClearPicker();picker.Close();return;}
            var selection=_group.PrepareIndexedFileBatchPlanSelection(initial.Ticket,string.Join("\n",chosen),_live());
            if(selection is null){Info("Scegli da 1 a 6 percorsi ancora in attesa.");return;}
            try {
                var metadata=_group.PrepareIndexedMetadataPreview(selection,groupOffset,_live());
                if(metadata is null){Info("Anteprima non disponibile o limite pacchetto superato.");return;}
                using var preview=AuditWindow("Contesto pubblico · solo metadati",620);
                var body=AuditPanel(preview);
                body.Controls.Add(AuditLine(Warning));
                body.Controls.Add(AuditLine("Byte pacchetto: "+metadata.PacketBytes+"; SHA-256: "+metadata.PacketSha256));
                body.Controls.Add(AuditDisplay(metadata.Packet,390));
                var status=AuditLine("Nessuna copia o invio.");body.Controls.Add(status);
                body.Controls.Add(Row(ActionButton("Conferma copia contesto solo metadati",()=>{
                    if(!Current()||_group.ConfirmIndexedMetadataCopy(metadata,true,_live()) is not { } packet){
                        ClearAuditText(body);preview.Close();return;}
                    try {Clipboard.SetText(packet);}catch {status.Text="Appunti non disponibili.";return;}
                    if(!Current()||_group.ConfirmIndexedMetadataCopy(metadata,true,_live())!=packet) {
                        ClearAuditText(body);preview.Close();ClearPicker();picker.Close();return;}
                    status.Text="Metadati copiati localmente. Incolla e invia tu, se vuoi. Nessun contenuto di file letto o invio verificato.";
                })));
                body.Controls.Add(Row(ActionButton("Conferma piano file",()=>preview.DialogResult=DialogResult.OK),
                    ActionButton("Annulla",preview.Close)));
                preview.Activated+=(_,_)=>{if(!Current()||_group.PrepareIndexedMetadataPreview(selection,groupOffset,_live())!=metadata){
                    ClearAuditText(body);preview.Close();}};
                var result=preview.ShowDialog(picker);ClearAuditText(body);
                if(result!=DialogResult.OK||!Current()||
                    !_group.BeginPlannedFileBatch(selection,true,_live()))return;
                started=true;picker.DialogResult=DialogResult.OK;
            } finally {if(!started)_group.CancelFileBatchPlanSelection(selection);}
        }),ActionButton("Chiudi",picker.Close)));
        picker.Activated+=(_,_)=>{if(!Current()){ClearPicker();picker.Close();}};
        Refresh();if(!alive)return false;
        picker.ShowDialog(owner);ClearPicker();
        return started;
    }

    private void OpenFileBatch()
    {
        while(!IsDisposed&&!Disposing&&OpenFileBatchOnce()) {}
    }
    private bool OpenFileBatchOnce()
    {
        using var dialog=AuditWindow("Audit multifile · lotto verificato",740);
        var body=AuditPanel(dialog);
        var plan=_group.PreparePlannedFileBatch(_live());
        bool refresh=false;
        if (plan is not null) {
            body.Controls.Add(AuditLine("Piano per "+NameFor(plan.Recipient)+" · "+plan.Repository+" · "+plan.Commit));
            body.Controls.Add(AuditDisplay(plan.Manifest,155));
            dialog.Activated+=(_,_)=>{
                if (_group.PreparePlannedFileBatch(_live())!=plan) {ClearAuditText(body);dialog.Close();}
            };
            if (plan.PendingPaths.Length!=0) {
                var pending=Choice("Percorso in attesa nel piano");
                pending.Width=620;pending.Items.AddRange(plan.PendingPaths.Split('\n'));
                body.Controls.Add(pending);
                body.Controls.Add(AuditLine("Scegli un file in attesa: prepara solo la scheda pubblica isolata vuota. Prima della lettura conferma ancora il file, il destinatario e l'aggiunta al lotto."));
                body.Controls.Add(Row(ActionButton("Prepara file scelto",()=>{
                    if (pending.SelectedItem is not string path ||
                        _group.PreparePlannedFile(plan,path,true,_live()) is not { } request) {
                        MessageBox.Show(dialog,"Seleziona un percorso in attesa del piano autorizzato.");return;
                    }
                    RequestedPublicFileLink=request;dialog.DialogResult=DialogResult.Yes;
                })));
            }
        } else if (!_group.HasFileBatch(_live())) {
            if (_group.PrepareIndexedBrowsePage(0,null,0,_live()) is { } inventory) {
                body.Controls.Add(Row(ActionButton("Scegli file dall'inventario verificato",()=>{
                    if (PrepareIndexedFileBatchPlan(dialog,inventory)) {refresh=true;dialog.Close();}
                }),ActionButton("Svuota inventario locale",()=>{
                    if(_group.PrepareIndexedBrowsePage(0,null,0,_live()) is not { } current||
                        !ReferenceEquals(current.Ticket,inventory.Ticket)) {ClearAuditText(body);dialog.Close();return;}
                    if(MessageBox.Show(dialog,"Svuotare l'inventario e i contatori locali?","AIVEXUS Nexus",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    _group.ClearIndexedInventory(inventory.Ticket,true,_live());
                    ClearAuditText(body);dialog.Close();
                })));
            } else body.Controls.Add(Row(ActionButton("Crea piano di file selezionati",()=>{
                if (PrepareNewFileBatchPlan(dialog)) {refresh=true;dialog.Close();}
            })));
        }
        var preview=_group.PrepareFileBatchPreview(_live());
        if (preview is null) {
            body.Controls.Add(AuditLine("Nessun file verificato nel lotto. Apri Audit file GitHub pubblico, seleziona Prepara aggiunta al lotto prima della lettura e conferma l'aggiunta. Puoi poi ripetere sullo stesso repository, commit e destinatario."));
        } else {
            body.Controls.Add(AuditLine(Warning));
            body.Controls.Add(AuditLine("Destinatario: "+NameFor(preview.Recipient)+". File selezionati: "+preview.Files+"; byte pacchetto: "+preview.PacketBytes+". Copertura parziale, non audit dell'intero repository."));
            body.Controls.Add(AuditDisplay(preview.Packet,390));
            var delivery=_group.GetIndexedBatchDeliveryState(preview,_live());
            var status=AuditLine(delivery is {OwnerDeclaredSubmitted:true}?
                "Invio dichiarato da te, non verificato. Nessuna analisi esterna dimostrata.":
                delivery is {ClipboardWritten:true}?"Pacchetto copiato localmente. Nessun invio verificato.":"Nessun invio eseguito.");
            body.Controls.Add(status);
            bool Current()=>!IsDisposed && !dialog.IsDisposed && !dialog.Disposing && dialog.Visible &&
                _group.PrepareFileBatchPreview(_live())==preview;
            var path=AuditInput("Percorso esatto della citazione",400);
            var first=AuditInput("Prima riga L",8);var last=AuditInput("Ultima riga L",8);
            var citation=AuditLine("");body.Controls.Add(path);body.Controls.Add(Row(first,last));
            body.Controls.Add(Row(ActionButton("Verifica righe",()=>{
                if (!Current()) {ClearAuditText(body);dialog.Close();return;}
                var text=int.TryParse(first.Text,out var start)&&int.TryParse(last.Text,out var end)?
                    _group.FileBatchCitation(preview,path.Text,start,end,_live()):null;
                citation.Text=text is null?"Citazione non presente nel lotto.":"Estratto verificato; la conclusione IA resta da valutare:\n"+text;
            })));
            body.Controls.Add(citation);
            body.Controls.Add(Row(ActionButton("Conferma copia lotto completo",()=>{
                if (!Current() || _group.ConfirmFileBatchCopy(preview,true,_live()) is not { } packet) {
                    ClearAuditText(body);dialog.Close();return;
                }
                try {Clipboard.SetText(packet);} catch {status.Text="Appunti non disponibili.";return;}
                // The exact packet may only acquire a local clipboard observation
                // after the native Clipboard.SetText call actually returned.
                if(!Current()||(delivery is not null&&!_group.RecordIndexedBatchClipboardSuccess(preview,_live()))) {
                    ClearAuditText(body);dialog.Close();return;}
                status.Text=delivery is null ?
                    "Lotto copiato. Incolla e invia tu nella scheda "+NameFor(preview.Recipient)+". Nessun invio verificato." :
                    "Lotto copiato per l'etichetta locale "+NameFor(preview.Recipient)+
                    ". Incolla e invia tu; il browser di sistema resta separato. Nessun invio verificato.";
            })));
            if(_group.GetIndexedBatchDeliveryState(preview,_live()) is not null) {
                body.Controls.Add(Row(ActionButton("Dichiara invio (non verificato)",()=>{
                    if(!Current()||MessageBox.Show(dialog,"Dichiari di avere incollato e inviato questo pacchetto esatto? Nessuna verifica esterna.",
                        "AIVEXUS Nexus",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    if(!Current()){ClearAuditText(body);dialog.Close();return;}
                    if(_group.RecordIndexedBatchOwnerDeclaration(preview,true,_live()))
                        status.Text="Invio dichiarato da te, non verificato. Nessuna analisi esterna dimostrata.";
                    else status.Text="Serve prima una copia locale di questo pacchetto esatto.";
                }),ActionButton("Concludi lotto locale e scegli il prossimo",()=>{
                    if(!Current()||MessageBox.Show(dialog,"Concludere il solo lotto locale? Il testo viene eliminato; resta la copertura locale, non una prova di invio.",
                        "AIVEXUS Nexus",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    if(!Current()){ClearAuditText(body);dialog.Close();return;}
                    if(_group.FinishIndexedFileBatchLocally(preview,true,_live())){refresh=true;ClearAuditText(body);dialog.Close();}
                })));
            }
            dialog.Activated+=(_,_)=>{if(!Current()){ClearAuditText(body);dialog.Close();}};
        }
        if (_group.IsIndexedFileBatch(plan,_live())) body.Controls.Add(Row(ActionButton("Annulla lotto locale (mantieni inventario)",()=>{
            if(!_group.IsIndexedFileBatch(plan,_live())) {ClearAuditText(body);dialog.Close();return;}
            if(MessageBox.Show(dialog,"Eliminare solo questo lotto e il suo testo? L'inventario e i lotti conclusi restano.","AIVEXUS Nexus",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            refresh=_group.CancelIndexedFileBatch(plan,true,_live());ClearAuditText(body);dialog.Close();
        })));
        else if (_group.HasFileBatch(_live())) body.Controls.Add(Row(ActionButton("Svuota lotto",()=>{
            if(MessageBox.Show(dialog,"Svuotare il lotto temporaneo?","AIVEXUS Nexus",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            _group.ClearFileBatch();ClearAuditText(body);dialog.Close();
        })));
        body.Controls.Add(Row(ActionButton("Chiudi",dialog.Close)));
        var result=dialog.ShowDialog(this);ClearAuditText(body);
        if (result==DialogResult.Yes && RequestedPublicFileLink is not null) {DialogResult=DialogResult.OK;return false;}
        return refresh;
    }

    private void OpenAudit()
    {
        var state = _group.GetAuditStatus(_live());
        if (state is null) {
            var ids = _group.Participants(_live());
            if (ids.Count < 2) { Info("Seleziona almeno due schede del gruppo."); return; }
            using var setup = AuditWindow("Nuovo audit a due · solo locale", 560);
            var panel = AuditPanel(setup);
            panel.Controls.Add(AuditLine("Due schede distinte. Prima abilita Lettura / audit per ciascuna nel repository esatto. Sono solo intenti locali, non accessi GitHub."));
            var a = Choice("Revisore A"); var b = Choice("Revisore B");
            foreach (var id in ids) {
                a.Items.Add(new Member(id,NameFor(id))); b.Items.Add(new Member(id,NameFor(id)));
            }
            panel.Controls.Add(Row(AuditLine("A"),a,AuditLine("B"),b));
            var repo = AuditInput("owner/repository",140); var commit = AuditInput("Commit esatto (40 caratteri esadecimali)",40);
            var brief = AuditInput("Brief ed evidenza scelti da te (max 2000 caratteri)",2000,true);
            panel.Controls.Add(repo); panel.Controls.Add(commit); panel.Controls.Add(AuditLine(Warning)); panel.Controls.Add(brief);
            panel.Controls.Add(Row(ActionButton("Fissa brief", () => {
                if (Selected(a) is not int first || Selected(b) is not int second ||
                    _group.StartAudit(repo.Text,commit.Text,brief.Text,first,second,_live()) is null) {
                    MessageBox.Show(setup,"Scegli due schede distinte ancora aperte con intento Lettura/audit sul repository esatto. Verifica commit e testo.","AIVEXUS Nexus",
                        MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return;
                }
                setup.DialogResult = DialogResult.OK;
            }), ActionButton("Annulla",setup.Close)));
            if (setup.ShowDialog(this) != DialogResult.OK) return;
            state = _group.GetAuditStatus(_live());
            if (state is null) { Info("Audit non più valido."); return; }
        }
        ShowAudit(state);
    }
    private static string AuditPacketText(NexusGroup.AuditBrief packet) =>
        "Repository: " + packet.Repository + "\r\nCommit: " + packet.Commit +
        "\r\nSHA256 brief: " + packet.Sha256 +
        "\r\n\r\nEsegui una revisione indipendente del brief. Indica prove, problemi e incertezze.\r\n\r\n" + packet.Brief;

    private void ShowAudit(NexusGroup.AuditStatus initial)
    {
        using var dialog = AuditWindow("Audit a due · risposte inserite da te");
        var panel = AuditPanel(dialog);
        panel.Controls.Add(AuditLine("Nessuna identità è verificata. Copia lo stesso brief in ciascuna scheda, incolla e invia tu. Torna in Nexus per importare separatamente le risposte."));
        var briefDisplay = AuditDisplay(AuditPacketText(initial.Brief)); panel.Controls.Add(briefDisplay);
        var auditActions = new List<Control>();
        var status = AuditLine(""); panel.Controls.Add(status);
        var id = initial.Brief.Id; var digest = initial.Brief.Sha256;
        bool opened = false;
        NexusGroup.AuditStatus? Current()
        {
            var current = _group.GetAuditStatus(_live());
            if (current is not null && current.Brief.Id == id && current.Brief.Sha256 == digest) return current;
            ClearAuditText(briefDisplay);
            briefDisplay.Visible = false;
            foreach (var action in auditActions) action.Enabled = false;
            status.Text = "Audit revocato, scaduto o sostituito. Chiudi questa finestra.";
            return null;
        }
        void Refresh()
        {
            if (Current() is not { } current) return;
            status.Text = "A · " + AuditMemberName(current.A) +
                (current.ImportedA ? " · risposta importata" : current.CopiedA ? " · brief copiato localmente" : current.PreparedA ? " · preparato, non copiato" : " · da preparare") +
                "\r\nB · " + AuditMemberName(current.B) +
                (current.ImportedB ? " · risposta importata" : current.CopiedB ? " · brief copiato localmente" : current.PreparedB ? " · preparato, non copiato" : " · da preparare");
        }
        void CopyBrief(NexusGroup.AuditMember member)
        {
            if (Current() is not { } current) return;
            using var preview = AuditWindow("Anteprima → " + AuditMemberName(member), 470);
            var body = AuditPanel(preview);
            body.Controls.Add(AuditLine(Warning)); body.Controls.Add(AuditDisplay(AuditPacketText(current.Brief),220));
            body.Controls.Add(Row(ActionButton("Conferma copia e apri scheda", () => preview.DialogResult = DialogResult.OK),
                ActionButton("Annulla",preview.Close)));
            preview.Activated += (_,_) => {
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; preview.Close(); }
            };
            var confirmation = preview.ShowDialog(dialog);
            ClearAuditText(body);
            if (Current() is null || confirmation != DialogResult.OK) return;
            // Bind the live opaque recipient and exact packet again *after* the
            // modal preview, then recheck read intentions immediately before copy.
            var live = _live();
            var prepared = _group.PrepareAuditBrief(id,digest,member.Serial,live);
            if (prepared is null || prepared != current.Brief || !_group.AuditBriefCurrent(id,digest,member.Serial,_live())) { Refresh(); return; }
            try { Clipboard.SetText(AuditPacketText(prepared)); }
            catch (System.Runtime.InteropServices.ExternalException) {
                Refresh();
                if (Current() is not null) status.Text += "\r\nAppunti non disponibili. Nessun invio; riprova.";
                return;
            }
            if (!_group.RecordAuditCopy(id,digest,member.Serial,_live())) { Refresh(); return; }
            if (_open(member.Serial)) { opened = true; dialog.Close(); }
            else status.Text = "Brief copiato, scheda non disponibile. Nessun invio automatico.";
        }
        void Import(NexusGroup.AuditMember member)
        {
            if (Current() is not { } current) return;
            bool copied = member.Serial == current.A.Serial ? current.CopiedA : current.CopiedB;
            bool imported = member.Serial == current.A.Serial ? current.ImportedA : current.ImportedB;
            if (!copied || imported) { status.Text = "Prima copia il brief per questa scheda; una sola risposta per revisore."; return; }
            using var entry = AuditWindow("Importa manualmente → " + AuditMemberName(member),435);
            var body = AuditPanel(entry);
            body.Controls.Add(AuditLine("Incolla tu la risposta di questa scheda al brief indicato. Fonte e indipendenza sono dichiarate da te, non verificate."));
            body.Controls.Add(AuditLine("SHA256 brief: "+digest)); body.Controls.Add(AuditLine(Warning));
            var response = AuditInput("Risposta (max 2000 caratteri)",2000,true); body.Controls.Add(response);
            body.Controls.Add(Row(ActionButton("Importa risposta dichiarata", () => {
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; entry.Close(); return; }
                if (!_group.ImportAuditReview(id,digest,member.Serial,response.Text,_live())) {
                    if (Current() is null) { ClearAuditText(body); body.Enabled = false; entry.Close(); return; }
                    MessageBox.Show(entry,"Audit non più valido oppure testo non idoneo. Nessuna risposta aggiunta.","AIVEXUS Nexus",
                        MessageBoxButtons.OK,MessageBoxIcon.Information); return;
                }
                entry.DialogResult = DialogResult.OK;
            }), ActionButton("Annulla",entry.Close)));
            entry.Activated += (_,_) => {
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; entry.Close(); }
            };
            entry.ShowDialog(dialog); ClearAuditText(body); Refresh();
        }
        void Compare()
        {
            if (Current() is null) return;
            var pair = _group.GetAuditPair(id,digest,_live());
            if (pair is null) { if (Current() is not null) status.Text = "Importa entrambe le risposte indipendenti prima di confrontarle."; return; }
            using var comparison = AuditWindow("Confronto A/B · fonti dichiarate");
            var body = AuditPanel(comparison);
            body.Controls.Add(AuditLine("A · "+AuditMemberName(pair.ReviewerA.Member)));
            body.Controls.Add(AuditDisplay(pair.ReviewerA.OwnerImportedText,145));
            body.Controls.Add(AuditLine("B · "+AuditMemberName(pair.ReviewerB.Member)));
            body.Controls.Add(AuditDisplay(pair.ReviewerB.OwnerImportedText,145));
            body.Controls.Add(AuditLine("Confronto manuale: nessun verdetto o modifica automatica."));
            var agreement = AuditInput("Accordi (scrivi tu)",2000,true);
            var dissent = AuditInput("Divergenze (scrivi tu)",2000,true);
            body.Controls.Add(agreement); body.Controls.Add(dissent);
            body.Controls.Add(Row(ActionButton("Controlla sintesi locale", () => {
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; comparison.Close(); return; }
                var result = _group.ReconcileAudit(id,digest,agreement.Text,dissent.Text,_live());
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; comparison.Close(); return; }
                MessageBox.Show(comparison,result is null ? "Audit non valido o sintesi non idonea."
                    : "Limiti e testo accettati. Non è un verdetto verificato; sintesi non salvata né inviata.","AIVEXUS Nexus",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }),ActionButton("Chiudi",comparison.Close)));
            comparison.Activated += (_,_) => {
                if (Current() is null) { ClearAuditText(body); body.Enabled = false; comparison.Close(); }
            };
            comparison.ShowDialog(dialog); ClearAuditText(body); Refresh();
        }
        void AddActions(params Control[] controls)
        {
            auditActions.AddRange(controls); panel.Controls.Add(Row(controls));
        }
        AddActions(ActionButton("Copia brief → A", () => CopyBrief(initial.A)), ActionButton("Importa risposta A", () => Import(initial.A)));
        AddActions(ActionButton("Copia brief → B", () => CopyBrief(initial.B)), ActionButton("Importa risposta B", () => Import(initial.B)));
        AddActions(ActionButton("Confronta A/B",Compare), ActionButton("Annulla audit", () => {
            if (Current() is not null && MessageBox.Show(dialog,"Eliminare l'audit locale e le risposte importate?","AIVEXUS Nexus",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) == DialogResult.Yes &&
                Current() is not null) { _group.CancelAudit(); Refresh(); dialog.Close(); }
        }));
        panel.Controls.Add(ActionButton("Chiudi (mantieni audit)",dialog.Close));
        dialog.Activated += (_,_) => Refresh();
        Refresh(); dialog.ShowDialog(this); ClearAuditText(briefDisplay); ClearAuditText(status);
        if (opened) Close();
    }
    private void RevokeIntents()
    {
        if (!ReadIntentTarget(out var member,out var repo)) { Info("Scegli scheda e repository esatto."); return; }
        _group.RevokeIntents(member,repo,_live()); LoadIntents(); Notice("Intenzioni locali revocate.");
    }
    private static string MessageOrigin(NexusGroup.Message message) =>
        message.Role == NexusGroup.Role.Owner ? "Tu" :
        "Scheda " + message.Source + LabelSuffix(message.Label, message.CustomLabel) +
        (message.Role == NexusGroup.Role.External ? " · risposta copiata da te (non verificata)" : " · evidenza scelta da te");

    private void RefreshTimeline()
    {
        _timeline.Items.Clear();
        foreach(var message in _group.Messages) {
            var origin = MessageOrigin(message);
            var excerpt = message.Payload.Replace('\n',' ').Replace('\r',' ');
            if (excerpt.Length > 120) excerpt = excerpt[..120] + "…";
            _timeline.Items.Add(new Entry(message,origin + ": " + excerpt));
        }
    }
    private void AddMessage()
    {
        var role = _role.SelectedIndex switch { 0 => NexusGroup.Role.Owner, 1 => NexusGroup.Role.Evidence, _ => NexusGroup.Role.External };
        var source = role == NexusGroup.Role.Owner ? 0 : Selected(_source) ?? 0;
        if (_group.Add(role,source,(NexusGroup.Kind)_kind.SelectedIndex,_text.Text,_live()) is null) {
            Info("Contenuto non idoneo, limite raggiunto o scheda assente."); return;
        }
        _text.Clear(); RefreshTimeline(); Notice("Messaggio locale aggiunto.");
    }
    private void ClearChat()
    {
        if (MessageBox.Show(this,"Svuotare i messaggi locali?","AIVEXUS Nexus",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _group.ClearMessages(); _text.Clear(); RefreshTimeline(); Notice("Chat svuotata.");
    }
    // Reading does not choose a recipient, construct a preview, copy, or
    // invoke the browser callback. Preserve the provenance snapshot.
    private void ReadMessage()
    {
        if (_timeline.SelectedItem is not Entry entry ||
            !_group.Messages.Any(m => m.Id == entry.Message.Id)) {
            Info("Scegli un messaggio."); return;
        }
        var message = entry.Message;
        using var dialog = new Form { Text = "Messaggio locale", Width = 620, Height = 430,
            MinimumSize = new(420,260), StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var origin = new Label { Text = MessageOrigin(message), Dock = DockStyle.Top, Height = 46, UseMnemonic = false };
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new(12) };
        var detail = new Label { Text = message.Payload, UseMnemonic = false, AutoSize = true,
            MaximumSize = new(550,0), AccessibleName = "Contenuto completo del messaggio" };
        scroll.Resize += (_,_) => detail.MaximumSize = new(Math.Max(180, scroll.ClientSize.Width - 36),0);
        scroll.Controls.Add(detail);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var close = new Button { Text = "Chiudi", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(close);
        dialog.Controls.Add(scroll); dialog.Controls.Add(origin); dialog.Controls.Add(buttons); dialog.CancelButton = close;
        dialog.ShowDialog(this);
    }

    private void Forward()
    {
        if (_timeline.SelectedItem is not Entry entry || Selected(_recipient) is not int recipient ||
            _group.Forward(entry.Message.Id,recipient,_live()) is not { } preview) {
            Info("Scegli messaggio e destinatario aperto."); return;
        }
        using var dialog = new Form { Text = "Anteprima → " + NameFor(recipient), Width = 620, Height = 430,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var note = new Label { Text = Warning, Dock = DockStyle.Top, Height = 66 };
        var payload = new TextBox { Text = preview.Payload, Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, ShortcutsEnabled = false, ScrollBars = ScrollBars.Vertical, AccessibleName = "Contenuto esatto da copiare" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var cancel = new Button { Text = "Annulla", AutoSize = true, DialogResult = DialogResult.Cancel };
        var confirm = new Button { Text = "Copia e apri scheda", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.Add(cancel); buttons.Controls.Add(confirm);
        dialog.Controls.Add(payload); dialog.Controls.Add(note); dialog.Controls.Add(buttons); dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK || !_group.StillCurrent(preview,_live())) return;
        // No clipboard read or paste. The owner performs any submission.
        try { Clipboard.SetText(preview.Payload); }
        catch (System.Runtime.InteropServices.ExternalException) { Info("Appunti non disponibili. Nessuna scheda aperta."); return; }
        if (_open(recipient)) { Notice("Copiato. Incolla tu, se vuoi."); Close(); }
        else Info("Copiato localmente; scheda non più aperta.");
    }
}
