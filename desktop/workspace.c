#include <gtk/gtk.h>
#include <string.h>

static GtkWidget *window;
static GtkWidget *headline;
static GtkWidget *network_note;
static GtkWidget *network_controls;
static gboolean busy;

static const gchar *style =
    "window, dialog { background: #101b27; color: #e2eceb; }"
    "headerbar { background: #152433; color: #dbe9e7; box-shadow: none; "
    "border-bottom: 1px solid #293d4e; padding: 7px 14px; }"
    "label { color: #e2eceb; }"
    "button { background: #1c3041; border: 1px solid #365166; border-radius: 8px; "
    "padding: 8px 12px; box-shadow: none; }"
    "button:hover { background: #29475b; }"
    "button:disabled label { color: #718997; }"
    ".subtle { color: #a4b8c2; }"
    ".brand { color: #9ae8c4; font-weight: bold; letter-spacing: 2px; }"
    ".hero { font-size: 32px; font-weight: bold; }"
    ".status { color: #9ae8c4; font-size: 17px; font-weight: bold; }"
    ".card { background-color: #162635; border: 1px solid #304758; border-radius: 14px; padding: 16px; }"
    ".card-title { font-size: 15px; font-weight: bold; }"
    ".section { font-size: 22px; font-weight: bold; }"
    "entry, textview, textview text, treeview.view { background: #142330; color:#e2eceb; }"
    "stackswitcher button:checked { background: #326052; border-color: #629d86; }";

static void set_class(GtkWidget *widget, const gchar *name)
{
    gtk_style_context_add_class(gtk_widget_get_style_context(widget), name);
}

static GtkWidget *label(const gchar *text, const gchar *name)
{
    GtkWidget *widget = gtk_label_new(text);
    gtk_label_set_xalign(GTK_LABEL(widget), 0.0f);
    gtk_label_set_line_wrap(GTK_LABEL(widget), TRUE);
    if (name)
        set_class(widget, name);
    return widget;
}

static void pack(GtkWidget *box, GtkWidget *child)
{
    gtk_box_pack_start(GTK_BOX(box), child, FALSE, FALSE, 0);
}

static void dialog_error(const gchar *message)
{
    GtkWidget *dialog = gtk_message_dialog_new(GTK_WINDOW(window), GTK_DIALOG_MODAL,
                                              GTK_MESSAGE_ERROR, GTK_BUTTONS_CLOSE,
                                              "%s", message);
    gtk_dialog_run(GTK_DIALOG(dialog));
    gtk_widget_destroy(dialog);
}

static void network_done(GObject *object, GAsyncResult *result, gpointer data)
{
    gboolean is_status = GPOINTER_TO_INT(data);
    GSubprocess *process = G_SUBPROCESS(object);
    gchar *output = NULL;
    gchar *errors = NULL;
    GError *error = NULL;
    gboolean read = g_subprocess_communicate_utf8_finish(process, result, &output, &errors, &error);
    gboolean success = read && g_subprocess_get_successful(process);
    if (output)
        g_strstrip(output);
    if (errors)
        g_strstrip(errors);
    if (is_status) {
        gtk_label_set_text(GTK_LABEL(headline), success ? output : "Network state unavailable");
    } else if (success) {
        gtk_label_set_text(GTK_LABEL(network_note), output);
        if (strstr(output, "Direct") || strstr(output, "·"))
            gtk_label_set_text(GTK_LABEL(headline), output);
    } else {
        gtk_label_set_text(GTK_LABEL(network_note), errors && *errors ? errors :
                           (error ? error->message : "The operation failed."));
    }
    g_clear_error(&error);
    g_free(output);
    g_free(errors);
    busy = FALSE;
    if (!is_status)
        gtk_widget_set_sensitive(network_controls, TRUE);
}

static void network(const gchar *action, const gchar *input)
{
    if (busy)
        return;
    gboolean is_status = g_str_equal(action, "status");
    GError *error = NULL;
    GSubprocess *process = g_subprocess_new(G_SUBPROCESS_FLAGS_STDIN_PIPE |
                                           G_SUBPROCESS_FLAGS_STDOUT_PIPE |
                                           G_SUBPROCESS_FLAGS_STDERR_PIPE,
                                           &error, "/usr/bin/sudo", "-n",
                                           "/usr/libexec/razibu-net", action, NULL);
    if (!process) {
        gtk_label_set_text(GTK_LABEL(network_note), error->message);
        g_error_free(error);
        return;
    }
    busy = TRUE;
    if (!is_status) {
        gtk_widget_set_sensitive(network_controls, FALSE);
        gtk_label_set_text(GTK_LABEL(network_note), "Applying network settings…");
    }
    g_subprocess_communicate_utf8_async(process, input, NULL, network_done, GINT_TO_POINTER(is_status));
    g_object_unref(process);
}

static gboolean refresh(gpointer data)
{
    (void)data;
    network("status", NULL);
    return G_SOURCE_CONTINUE;
}

static void launch(GtkButton *button, gpointer program)
{
    (void)button;
    const gchar *argv[] = {program, NULL};
    GError *error = NULL;
    GSubprocess *process = g_subprocess_newv(argv, G_SUBPROCESS_FLAGS_NONE, &error);
    if (process)
        g_object_unref(process);
    else {
        dialog_error(error->message);
        g_error_free(error);
    }
}

static void network_click(GtkButton *button, gpointer action_arg)
{
    (void)button;
    const gchar *action = action_arg;
    if (g_str_equal(action, "direct")) {
        GtkWidget *confirm = gtk_message_dialog_new(GTK_WINDOW(window), GTK_DIALOG_MODAL,
                                                   GTK_MESSAGE_QUESTION, GTK_BUTTONS_CANCEL,
                                                   "Connect directly for this session?");
        gtk_message_dialog_format_secondary_text(GTK_MESSAGE_DIALOG(confirm),
                                                 "Internet traffic will use your current network without a VPN.");
        gtk_dialog_add_button(GTK_DIALOG(confirm), "Connect directly", GTK_RESPONSE_ACCEPT);
        gint response = gtk_dialog_run(GTK_DIALOG(confirm));
        gtk_widget_destroy(confirm);
        if (response != GTK_RESPONSE_ACCEPT)
            return;
    }
    network(action, NULL);
}

static void import_vpn(GtkButton *button, gpointer data)
{
    (void)button;
    (void)data;
    GtkFileChooserNative *chooser = gtk_file_chooser_native_new("Choose a WireGuard profile",
        GTK_WINDOW(window), GTK_FILE_CHOOSER_ACTION_OPEN, "Connect VPN", "Cancel");
    if (g_file_test("/media/usb", G_FILE_TEST_IS_DIR))
        gtk_file_chooser_set_current_folder(GTK_FILE_CHOOSER(chooser), "/media/usb");
    GtkFileFilter *filter = gtk_file_filter_new();
    gtk_file_filter_set_name(filter, "WireGuard profile (.conf)");
    gtk_file_filter_add_pattern(filter, "*.conf");
    gtk_file_chooser_add_filter(GTK_FILE_CHOOSER(chooser), filter);
    if (gtk_native_dialog_run(GTK_NATIVE_DIALOG(chooser)) == GTK_RESPONSE_ACCEPT) {
        GFile *file = gtk_file_chooser_get_file(GTK_FILE_CHOOSER(chooser));
        GError *error = NULL;
        GFileInputStream *stream = g_file_read(file, NULL, &error);
        gchar buffer[16386] = {0};
        gsize count = 0;
        if (stream && g_input_stream_read_all(G_INPUT_STREAM(stream), buffer, 16385, &count, NULL, &error) &&
            count < 16385 && g_utf8_validate(buffer, (gssize)count, NULL)) {
            network("vpn", buffer);
        } else {
            dialog_error(error ? error->message : "Choose a UTF-8 WireGuard file smaller than 16 KiB.");
        }
        g_clear_error(&error);
        g_clear_object(&stream);
        g_object_unref(file);
    }
    g_object_unref(chooser);
}

static void join_wifi(GtkButton *button, gpointer data)
{
    (void)button;
    (void)data;
    GtkWidget *dialog = gtk_dialog_new_with_buttons("Join Wi-Fi", GTK_WINDOW(window),
        GTK_DIALOG_MODAL, "Cancel", GTK_RESPONSE_CANCEL, "Join", GTK_RESPONSE_ACCEPT, NULL);
    GtkWidget *inside = gtk_dialog_get_content_area(GTK_DIALOG(dialog));
    gtk_container_set_border_width(GTK_CONTAINER(inside), 18);
    gtk_box_set_spacing(GTK_BOX(inside), 8);
    pack(inside, label("Network name", NULL));
    GtkWidget *ssid = gtk_entry_new();
    gtk_entry_set_max_length(GTK_ENTRY(ssid), 32);
    pack(inside, ssid);
    pack(inside, label("Password (leave blank for an open network)", "subtle"));
    GtkWidget *secret = gtk_entry_new();
    gtk_entry_set_visibility(GTK_ENTRY(secret), FALSE);
    gtk_entry_set_max_length(GTK_ENTRY(secret), 63);
    gtk_entry_set_activates_default(GTK_ENTRY(secret), TRUE);
    pack(inside, secret);
    gtk_dialog_set_default_response(GTK_DIALOG(dialog), GTK_RESPONSE_ACCEPT);
    gtk_widget_show_all(dialog);
    if (gtk_dialog_run(GTK_DIALOG(dialog)) == GTK_RESPONSE_ACCEPT) {
        gchar *payload = g_strdup_printf("%s\n%s", gtk_entry_get_text(GTK_ENTRY(ssid)),
                                                   gtk_entry_get_text(GTK_ENTRY(secret)));
        network("wifi-join", payload);
        g_free(payload);
    }
    gtk_widget_destroy(dialog);
}

static GtkWidget *button(const gchar *text, GCallback callback, gpointer data)
{
    GtkWidget *widget = gtk_button_new_with_label(text);
    g_signal_connect(widget, "clicked", callback, data);
    return widget;
}

static void files(GtkButton *source, gpointer data)
{
    (void)source;
    (void)data;
    GtkFileChooserNative *chooser = gtk_file_chooser_native_new("Session files", GTK_WINDOW(window),
        GTK_FILE_CHOOSER_ACTION_OPEN, "View file", "Close");
    gtk_file_chooser_set_current_folder(GTK_FILE_CHOOSER(chooser), g_get_home_dir());
    if (gtk_native_dialog_run(GTK_NATIVE_DIALOG(chooser)) == GTK_RESPONSE_ACCEPT) {
        gchar *path = gtk_file_chooser_get_filename(GTK_FILE_CHOOSER(chooser));
        if (path) {
            const gchar *argv[] = {"/usr/bin/razibu-browser", "--new-tab", path, NULL};
            GError *error = NULL;
            GSubprocess *process = g_subprocess_newv(argv, G_SUBPROCESS_FLAGS_NONE, &error);
            if (process)
                g_object_unref(process);
            else {
                dialog_error(error->message);
                g_error_free(error);
            }
            g_free(path);
        }
    }
    g_object_unref(chooser);
}

static void diagnostics(GtkButton *source, gpointer data)
{
    (void)source;
    (void)data;
    const gchar *argv[] = {"/usr/bin/foot", "/bin/bash", "-c",
        "printf '\\nKernel\\n'; uname -sr; printf '\\nDetected network interfaces\\n'; "
        "nmcli device status; printf '\\nPCI devices and loaded drivers\\n'; "
        "lspci -k; printf '\\n'; exec /bin/bash", NULL};
    GError *error = NULL;
    GSubprocess *process = g_subprocess_newv(argv, G_SUBPROCESS_FLAGS_NONE, &error);
    if (process)
        g_object_unref(process);
    else {
        dialog_error(error->message);
        g_error_free(error);
    }
}

static GtkWidget *card(const gchar *title, const gchar *body, GtkWidget *control)
{
    GtkWidget *box = gtk_box_new(GTK_ORIENTATION_VERTICAL, 9);
    set_class(box, "card");
    pack(box, label(title, "card-title"));
    pack(box, label(body, "subtle"));
    if (control) {
        gtk_widget_set_halign(control, GTK_ALIGN_START);
        pack(box, control);
    }
    return box;
}

static GtkWidget *page(void)
{
    GtkWidget *box = gtk_box_new(GTK_ORIENTATION_VERTICAL, 13);
    gtk_container_set_border_width(GTK_CONTAINER(box), 24);
    return box;
}

static void activate(GtkApplication *app, gpointer data)
{
    gboolean show_files = GPOINTER_TO_INT(data);
    window = gtk_application_window_new(app);
    gtk_window_set_default_size(GTK_WINDOW(window), 770, 530);
    gtk_window_set_title(GTK_WINDOW(window), "rAzibu Workspace");
    GtkCssProvider *provider = gtk_css_provider_new();
    gtk_css_provider_load_from_data(provider, style, -1, NULL);
    gtk_style_context_add_provider_for_screen(gdk_screen_get_default(), GTK_STYLE_PROVIDER(provider),
                                              GTK_STYLE_PROVIDER_PRIORITY_APPLICATION);
    g_object_unref(provider);

    GtkWidget *stack = gtk_stack_new();
    gtk_stack_set_transition_type(GTK_STACK(stack), GTK_STACK_TRANSITION_TYPE_CROSSFADE);
    GtkWidget *header = gtk_header_bar_new();
    gtk_header_bar_set_show_close_button(GTK_HEADER_BAR(header), TRUE);
    gtk_header_bar_pack_start(GTK_HEADER_BAR(header), label("rAzibu", "brand"));
    GtkWidget *switcher = gtk_stack_switcher_new();
    gtk_stack_switcher_set_stack(GTK_STACK_SWITCHER(switcher), GTK_STACK(stack));
    gtk_header_bar_set_custom_title(GTK_HEADER_BAR(header), switcher);
    gtk_window_set_titlebar(GTK_WINDOW(window), header);
    gtk_container_add(GTK_CONTAINER(window), stack);

    GtkWidget *home = page();
    pack(home, label("Your workspace", "hero"));
    pack(home, label("This live session runs in memory.", "subtle"));
    headline = label("Checking network…", "status");
    GtkWidget *privacy_card = card("Connection", "Choose how this session can reach the internet.", NULL);
    pack(privacy_card, headline);
    pack(home, privacy_card);
    GtkWidget *apps = gtk_box_new(GTK_ORIENTATION_HORIZONTAL, 10);
    gtk_box_set_homogeneous(GTK_BOX(apps), TRUE);
    gtk_box_pack_start(GTK_BOX(apps), card("Firefox ESR", "Browse with tracking protection.",
        button("Open Firefox", G_CALLBACK(launch), "/usr/bin/razibu-browser")), TRUE, TRUE, 0);
    gtk_box_pack_start(GTK_BOX(apps), card("Session files", "Open downloads and local files.",
        button("Browse files", G_CALLBACK(files), NULL)), TRUE, TRUE, 0);
    gtk_box_pack_start(GTK_BOX(apps), card("Terminal", "Run shell commands.",
        button("Open Terminal", G_CALLBACK(launch), "/usr/bin/foot")), TRUE, TRUE, 0);
    pack(home, apps);

    GtkWidget *network_page = page();
    pack(network_page, label("Network control", "section"));
    GtkWidget *options = gtk_box_new(GTK_ORIENTATION_VERTICAL, 10);
    network_controls = options;
    GtkWidget *actions = gtk_box_new(GTK_ORIENTATION_HORIZONTAL, 8);
    pack(actions, button("Join Wi-Fi", G_CALLBACK(join_wifi), NULL));
    pack(actions, button("Scan for Wi-Fi", G_CALLBACK(network_click), "wifi-list"));
    pack(actions, button("Open USB read-only", G_CALLBACK(network_click), "usb-attach"));
    pack(actions, button("Detach USB", G_CALLBACK(network_click), "usb-detach"));
    pack(options, actions);
    GtkWidget *vpn = gtk_box_new(GTK_ORIENTATION_HORIZONTAL, 8);
    pack(vpn, button("Import WireGuard profile", G_CALLBACK(import_vpn), NULL));
    pack(vpn, button("Lock network", G_CALLBACK(network_click), "locked"));
    pack(vpn, button("Allow direct connection", G_CALLBACK(network_click), "direct"));
    pack(options, vpn);
    pack(network_page, options);
    pack(network_page, label("Use a full-tunnel WireGuard profile from your VPN provider. "
                            "The network lock blocks ordinary traffic outside the tunnel.", "subtle"));
    network_note = label("", "status");
    gtk_label_set_selectable(GTK_LABEL(network_note), TRUE);
    pack(network_page, network_note);

    GtkWidget *device = page();
    pack(device, label("Device", "section"));
    pack(device, card("Hardware setup", "Linux loads supported graphics, input, audio, and networking drivers as hardware is detected.",
                      button("Open diagnostics", G_CALLBACK(diagnostics), NULL)));
    pack(device, card("Live storage", "Downloads and settings in your home folder disappear at shutdown. "
                      "The system does not automatically mount internal disks.", NULL));

    gtk_stack_add_titled(GTK_STACK(stack), home, "workspace", "Workspace");
    gtk_stack_add_titled(GTK_STACK(stack), network_page, "network", "Network");
    gtk_stack_add_titled(GTK_STACK(stack), device, "device", "Device");
    gtk_widget_show_all(window);
    g_timeout_add_seconds(4, refresh, NULL);
    refresh(NULL);
    if (show_files)
        files(NULL, NULL);
}

int main(int argc, char **argv)
{
    gboolean show_files = argc == 2 && g_str_equal(argv[1], "--files");
    if (show_files)
        argc = 1;
    GtkApplication *app = gtk_application_new("org.razibu.Workspace", G_APPLICATION_NON_UNIQUE);
    g_signal_connect(app, "activate", G_CALLBACK(activate), GINT_TO_POINTER(show_files));
    int status = g_application_run(G_APPLICATION(app), argc, argv);
    g_object_unref(app);
    return status;
}
