using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using NinOS.Domain;
using NinOS.Domain.ViewModels;
using NinOS.Infrastructure.Logging;
using NinOS.Infrastructure.Repositories.Interfaces;
using NinOS.Infrastructure.Services.Implementations;
using NinOS.Infrastructure.Services.Interfaces;
using NinOS.UI.Common;

namespace NinOS.UI.Common.ViewModels
{
    public class billable_item
    {
        public int id_product { get; set; }
        public int id_promotion { get; set; }
        public string code { get; set; } = string.Empty;
        public string name { get; set; } = string.Empty;
        public string category { get; set; } = string.Empty;
        public decimal unit_price_usd { get; set; }
        public int available_stock { get; set; }
        public bool is_out_of_stock => available_stock <= 0;
        public Dictionary<int, decimal> price_by_list { get; set; } = new Dictionary<int, decimal>();
    }

    public class note_price_list_option
    {
        public int? id_price_list { get; set; }
        public string name { get; set; } = string.Empty;
    }

    public class note_detail_row : ViewModelBase
    {
        private readonly IEnumerable<billable_item> _all_items_ref;
        private readonly ObservableCollection<note_detail_row>? _owner;
        private readonly DispatcherTimer _filter_debounce;
        private billable_item? _selected_item;
        private string _item_search_text = string.Empty;
        private string _item_search_code = string.Empty;
        private int _quantity;
        private decimal _unit_price_usd;
        private string _promo_price_usd_text = string.Empty;
        private decimal _subtotal_usd;
        private bool _show_search_popup_text;
        private bool _show_search_popup_code;
        private decimal _promo_price_unit;
        private decimal _promo_discount_per_unit;
        private int? _selected_price_list_id;
        private note_price_list_option? _selected_price_list_option;

        public ObservableCollection<billable_item> available_items { get; }
        public ObservableCollection<note_price_list_option> available_price_lists { get; set; } = new ObservableCollection<note_price_list_option>();

        public bool show_search_popup_text
        {
            get { return _show_search_popup_text; }
            set { _show_search_popup_text = value; on_property_changed(); }
        }

        public bool show_search_popup_code
        {
            get { return _show_search_popup_code; }
            set { _show_search_popup_code = value; on_property_changed(); }
        }

        public string item_search_text
        {
            get { return _item_search_text; }
            set
            {
                if (_item_search_text == value) return;
                _item_search_text = value;

                if (string.IsNullOrWhiteSpace(_item_search_text))
                {
                    _selected_item = null;
                    _item_search_code = string.Empty;
                    _unit_price_usd = 0;
                    _promo_price_usd_text = string.Empty;
                    on_property_changed(nameof(selected_item));
                    on_property_changed(nameof(item_search_code));
                    on_property_changed(nameof(unit_price_usd));
                    on_property_changed(nameof(promo_price_usd_text));
                }

                _filter_debounce.Stop();
                _filter_debounce.Start();
            }
        }

        public string item_search_code
        {
            get { return _item_search_code; }
            set
            {
                if (_item_search_code == value) return;
                _item_search_code = value;

                if (string.IsNullOrWhiteSpace(_item_search_code))
                {
                    _selected_item = null;
                    _item_search_text = string.Empty;
                    _unit_price_usd = 0;
                    _promo_price_usd_text = string.Empty;
                    on_property_changed(nameof(selected_item));
                    on_property_changed(nameof(item_search_text));
                    on_property_changed(nameof(unit_price_usd));
                    on_property_changed(nameof(promo_price_usd_text));
                }

                _filter_debounce.Stop();
                _filter_debounce.Start();
            }
        }

        public int? selected_price_list_id
        {
            get { return _selected_price_list_id; }
            set
            {
                if (_selected_price_list_id == value) return;
                _selected_price_list_id = value;
                _selected_price_list_option = available_price_lists.FirstOrDefault(o => o.id_price_list == value);
                on_property_changed();
                on_property_changed(nameof(selected_price_list_option));
                ApplyPriceForCurrentList();
                calculate_subtotal();
            }
        }

        /// <summary>
        /// Opcion del selector de lista del renglon. Se enlaza el objeto y no el id
        /// porque la lista Principal viaja con id nulo: con SelectedValue WPF
        /// interpreta null como "sin seleccion" y no deja volver a Principal una vez
        /// que se eligio otra lista.
        /// </summary>
        public note_price_list_option? selected_price_list_option
        {
            get { return _selected_price_list_option; }
            set
            {
                var opcion = value ?? available_price_lists.FirstOrDefault();
                if (ReferenceEquals(_selected_price_list_option, opcion)) return;
                _selected_price_list_option = opcion;
                _selected_price_list_id = opcion?.id_price_list;
                on_property_changed();
                on_property_changed(nameof(selected_price_list_id));
                ApplyPriceForCurrentList();
                calculate_subtotal();
            }
        }

        public bool is_promotion_row
        {
            get { return _selected_item != null && _selected_item.id_promotion > 0; }
        }

        public bool is_price_list_selector_enabled
        {
            get { return !is_promotion_row; }
        }

        private void ApplyPriceForCurrentList()
        {
            if (_selected_item == null) return;
            if (is_promotion_row)
            {
                unit_price_usd = _selected_item.unit_price_usd;
                return;
            }

            unit_price_usd = price_resolver.resolve(
                _selected_item.unit_price_usd,
                _selected_item.price_by_list,
                _selected_price_list_id);
        }

        public billable_item? selected_item
        {
            get { return _selected_item; }
            set
            {
                if (_selected_item == value) return;
                _selected_item = value;
                show_search_popup_text = false;
                show_search_popup_code = false;
                if (_selected_item != null)
                {
                    ApplyPriceForCurrentList();
                    _item_search_code = _selected_item.code;
                    _item_search_text = _selected_item.name;

                    if (_quantity <= 0) _quantity = 1;
                }
                on_property_changed(nameof(item_search_code));
                on_property_changed(nameof(item_search_text));
                on_property_changed(nameof(quantity));
                on_property_changed(nameof(is_promotion_row));
                on_property_changed(nameof(is_price_list_selector_enabled));
                calculate_subtotal();
            }
        }

        public int quantity
        {
            get { return _quantity; }
            set
            {
                int new_value = value < 0 ? 0 : value;
                if (_quantity == new_value) return;
                _quantity = new_value;
                on_property_changed();
                calculate_subtotal();
            }
        }

        public decimal unit_price_usd
        {
            get { return _unit_price_usd; }
            set
            {
                if (value < 0) throw new ArgumentException();
                _unit_price_usd = value;
                on_property_changed();
                calculate_subtotal();
            }
        }

        public string promo_price_usd_text
        {
            get { return _promo_price_usd_text; }
            set
            {
                if (_promo_price_usd_text == value) return;
                _promo_price_usd_text = value;
                on_property_changed();
                calculate_subtotal();
            }
        }

        public decimal subtotal_usd
        {
            get { return _subtotal_usd; }
            private set
            {
                _subtotal_usd = value;
                on_property_changed();
            }
        }

        public decimal promo_price_usd
        {
            get { return _promo_price_unit; }
        }

        public decimal promo_discount_per_unit_usd
        {
            get { return _promo_discount_per_unit; }
        }

        public Func<bool>? is_promo_provider;
        public Func<decimal>? promo_percentage_provider;

        public bool is_promo_mode
        {
            get { return is_promo_provider?.Invoke() ?? false; }
        }

        public Action? on_subtotal_changed;

        public ICommand select_item_command { get; }
        public ICommand toggle_popup_command { get; }

        public note_detail_row(IEnumerable<billable_item> items, ObservableCollection<note_detail_row>? owner = null, IEnumerable<price_list>? priceLists = null, string principalName = "Principal")
        {
            _all_items_ref = items;
            _owner = owner;
            available_items = new ObservableCollection<billable_item>();
            _quantity = 1;
            _unit_price_usd = 0;
            _subtotal_usd = 0;
            _selected_price_list_id = null;
            available_price_lists.Clear();
            available_price_lists.Add(new note_price_list_option { id_price_list = null, name = principalName });
            if (priceLists != null)
            {
                foreach (var pl in priceLists)
                    available_price_lists.Add(new note_price_list_option { id_price_list = pl.id_price_list, name = pl.name });
            }
            _selected_price_list_option = available_price_lists.FirstOrDefault();
            select_item_command = new RelayCommand(execute_select_item);
            toggle_popup_command = new RelayCommand(execute_toggle_popup);

            populate_available(null);

            _filter_debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _filter_debounce.Tick += (s, e) =>
            {
                _filter_debounce.Stop();
                filter_items();
                update_popups();
            };
        }

        private void execute_select_item(object? parameter)
        {
            if (parameter is billable_item item)
            {
                if (IsAlreadyInNote(item))
                {
                    AppDialog.Show($"El articulo '{item.name}' ya esta en la nota. Solo puedes colocarlo una vez.", "Item duplicado", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }

                selected_item = item;
                on_property_changed(nameof(is_promotion_row));
                on_property_changed(nameof(is_price_list_selector_enabled));
            }
        }

        private void execute_toggle_popup(object? parameter)
        {
            _filter_debounce.Stop();

            string kind = parameter as string ?? string.Empty;

            _item_search_text = string.Empty;
            _item_search_code = string.Empty;
            on_property_changed(nameof(item_search_text));
            on_property_changed(nameof(item_search_code));

            populate_available(null);

            bool has_items = available_items.Count > 0;
            if (!has_items)
            {
                show_search_popup_text = false;
                show_search_popup_code = false;
                return;
            }

            if (string.Equals(kind, "code", StringComparison.OrdinalIgnoreCase))
            {
                show_search_popup_code = !show_search_popup_code;
                show_search_popup_text = false;
            }
            else
            {
                show_search_popup_text = !show_search_popup_text;
                show_search_popup_code = false;
            }
        }

        private void update_popups()
        {
            bool has_items = available_items.Count > 0;
            bool text_filled = !string.IsNullOrWhiteSpace(_item_search_text);
            bool code_filled = !string.IsNullOrWhiteSpace(_item_search_code);

            show_search_popup_text = text_filled && has_items;
            show_search_popup_code = code_filled && has_items;
        }

        private void filter_items()
        {
            string? search_term = null;
            if (!string.IsNullOrWhiteSpace(_item_search_text))
            {
                search_term = _item_search_text;
            }
            else if (!string.IsNullOrWhiteSpace(_item_search_code))
            {
                search_term = _item_search_code;
            }

            if (search_term != null && _selected_item != null)
            {
                bool is_name_match = _selected_item.name != null && _selected_item.name.Equals(search_term, StringComparison.OrdinalIgnoreCase);
                bool is_code_match = _selected_item.code != null && _selected_item.code.Equals(search_term, StringComparison.OrdinalIgnoreCase);
                if (is_name_match || is_code_match)
                {
                    return;
                }
            }

            populate_available(search_term);
        }

        public bool SameItem(billable_item a, billable_item b)
        {
            if (a.id_product > 0 && b.id_product > 0) return a.id_product == b.id_product;
            if (a.id_promotion > 0 && b.id_promotion > 0) return a.id_promotion == b.id_promotion;
            return a.code == b.code;
        }

        private bool IsAlreadyInNote(billable_item item)
        {
            if (_owner == null) return false;
            foreach (note_detail_row r in _owner)
            {
                if (r == this) continue;
                if (r.selected_item != null && SameItem(r.selected_item, item)) return true;
            }
            return false;
        }

        private int UsedQuantityInOtherRows(billable_item item)
        {
            int used = 0;
            if (_owner == null) return used;
            foreach (note_detail_row r in _owner)
            {
                if (r == this) continue;
                if (r.selected_item != null && SameItem(r.selected_item, item)) used += r.quantity;
            }
            return used;
        }

        public int RemainingStock(billable_item item)
        {
            int remaining = item.available_stock - UsedQuantityInOtherRows(item);
            return remaining < 0 ? 0 : remaining;
        }

        public void refresh_available_items()
        {
            populate_available(null);
        }

        private static bool MatchesSearch(string? target, string query)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            if (target.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
            // Tolerancia de ortografía común: shampoo / champú / shampo
            if (query.Contains("shampoo", StringComparison.OrdinalIgnoreCase) && target.Contains("shampo", StringComparison.OrdinalIgnoreCase)) return true;
            if (query.Contains("champu", StringComparison.OrdinalIgnoreCase) && (target.Contains("shampo", StringComparison.OrdinalIgnoreCase) || target.Contains("shampoo", StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        private void populate_available(string? search_term)
        {
            available_items.Clear();
            foreach (billable_item p in _all_items_ref)
            {
                if (_owner != null && IsAlreadyInNote(p) && _selected_item == null) continue;

                bool matches = true;
                if (!string.IsNullOrWhiteSpace(search_term))
                {
                    string term = search_term.Trim();
                    bool name_match = MatchesSearch(p.name, term);
                    bool code_match = p.code != null && p.code.Contains(term, StringComparison.OrdinalIgnoreCase);
                    bool category_match = MatchesSearch(p.category, term);
                    matches = name_match || code_match || category_match;
                }
                if (!matches) continue;

                available_items.Add(p);
            }
        }

        public void recalculate_row()
        {
            calculate_subtotal();
        }

        private void calculate_subtotal()
        {
            if (is_promo_provider?.Invoke() ?? false)
            {
                decimal pct = promo_percentage_provider?.Invoke() ?? 0;
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;

                decimal unit = _unit_price_usd;
                decimal discount = unit * pct / 100m;
                decimal effective = unit - discount;
                if (effective < 0) effective = 0;

                _promo_discount_per_unit = discount;
                _promo_price_unit = effective;
                subtotal_usd = _quantity * effective;
            }
            else
            {
                decimal effective_price = _unit_price_usd;

                string normalized_promo = _promo_price_usd_text.Replace(",", ".");
                if (decimal.TryParse(normalized_promo, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal promo_price) && promo_price > 0)
                {
                    effective_price = promo_price;
                }

                _promo_price_unit = effective_price;
                _promo_discount_per_unit = 0;
                subtotal_usd = _quantity * effective_price;
            }

            on_property_changed(nameof(promo_price_usd));
            on_property_changed(nameof(promo_discount_per_unit_usd));
            on_property_changed(nameof(is_promo_mode));

            on_subtotal_changed?.Invoke();
        }
    }

    public class DeliveryNotesViewModel : ViewModelBase
    {
        private readonly IDeliveryNoteService _delivery_note_service;
        private readonly ICustomerService _customer_service;
        private readonly IInventoryService _inventory_service;
        private readonly IGenericRepository<seller> _seller_repository;
        private readonly IGenericRepository<note_type> _note_type_repository;
        private readonly ISellerService _seller_service;
        private readonly IPriceListService? _price_list_service;
        private readonly List<price_list> _active_price_lists = new List<price_list>();
        private string _principal_price_list_name = "Principal";
        private Dictionary<int, Dictionary<int, decimal>> _all_product_own_prices = new Dictionary<int, Dictionary<int, decimal>>();
        private bool _is_loading;
        private bool _is_updating_note_types;

        private List<customer> _all_customers_cache;
        private List<note_type> _all_note_types_cache;
        private List<zona> _seller_assigned_zones = new();
        private seller? _selected_seller;
        private int _correlative_request_id;
        private note_type? _selected_note_type;
        private note_price_list_option? _selected_note_price_list;
        public ObservableCollection<note_price_list_option> note_price_lists { get; } = new ObservableCollection<note_price_list_option>();

        public note_price_list_option? selected_note_price_list
        {
            get => _selected_note_price_list;
            set
            {
                if (ReferenceEquals(_selected_note_price_list, value)) return;
                _selected_note_price_list = value ?? note_price_lists.FirstOrDefault();
                on_property_changed();
                apply_note_price_list_to_rows();
            }
        }

        private void apply_note_price_list_to_rows()
        {
            int? list_id = _selected_note_price_list?.id_price_list;
            foreach (var row in note_details)
            {
                row.selected_price_list_id = list_id;
            }
            recalculate_total();
        }
        private customer? _selected_customer;
        private string _note_number = string.Empty;
        private DateTime _creation_date = DateTime.UtcNow;
        private DateTime _due_date = DateTime.UtcNow.AddDays(21);
        
        private decimal _gross_total_usd;
        private string _discount_percentage_text = "0";
        private decimal _discount_amount;
        private decimal _discounted_total_usd;
        private decimal _total_amount_usd;
        private string _header_title = BrandHeader.Title;
        private string _promo_discount_percentage_text = string.Empty;
        private decimal _promo_discount_amount;
        private string _volume_discount_percentage_text = string.Empty;
        private decimal _volume_discount_amount;
        
        private string _conditions_text = "DESCUENTO 10% . CONTADO\nSOLO CONTRA DESPACHO";
        private string _discount_conditions_text = "Descuento 10% SOLO\nCONTADO";
        private string _payment_header_label = string.Empty;
        private string _payment_transfer_label = string.Empty;
        private string _payment_account_label = string.Empty;
        private string _payment_movil_phone_label = string.Empty;

        private string _credit_days_text = "21";
        private int _credit_days = 21;
        private bool _is_syncing_dates;
        private decimal _total_con_descuento_volumen;
        private decimal _total_credito_volumen;

        /// <summary>
        /// Tipo de nota Volumen (VOL / VOLMAR). Solo estos manejan descuento por volumen
        /// y muestran los tres totales en el PDF.
        /// </summary>
        public bool es_nota_volumen
        {
            get
            {
                string? code = _selected_note_type?.code;
                return _selected_note_type?.es_volumen == true || NoteTypeCodes.es_volumen(code);
            }
        }

        /// <summary>
        /// Visible solo en VOL / VOLMAR. En General y Pro Venta el renglon de descuento por
        /// volumen se oculta completo para que no se deje un porcentaje a medias.
        /// </summary>
        public Visibility volume_visibility
        {
            get { return es_nota_volumen ? Visibility.Visible : Visibility.Collapsed; }
        }

        /// <summary>
        /// Porcentaje de descuento por volumen vigente. En General y Pro Venta siempre
        /// es 0 aunque quede texto escrito en el campo: la UI lo oculta.
        /// </summary>
        private decimal parsed_volume_percentage()
        {
            if (!es_nota_volumen) return 0m;
            string normalized = string.IsNullOrWhiteSpace(_volume_discount_percentage_text)
                ? "0" : _volume_discount_percentage_text.Replace(",", ".");
            return decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed)
                ? parsed
                : 0m;
        }
        private string _promo_title_text = "PROMOCIÓN";
        private string _customer_code_text = string.Empty;
        private string _contact_name_text = string.Empty;
        private string _observations_text = string.Empty;

        public ObservableCollection<seller> sellers { get; }
        public ObservableCollection<note_type> note_type_options { get; }
        public ObservableCollection<customer> filtered_customers { get; }
        public ObservableCollection<customer> filtered_customers_display { get; }
        public ObservableCollection<billable_item> all_items { get; }
        public ObservableCollection<note_detail_row> note_details { get; }

        public ICommand add_item_command { get; }
        public ICommand remove_item_command { get; }
        public ICommand save_note_command { get; }
        private bool _is_saving_note;
        public ICommand reset_payment_details_command { get; }
        public ICommand select_customer_command { get; }
        public ICommand toggle_customer_popup_command { get; }

        public Action? OnNoteSaved;
        public Action? RequestRevertSellerSelection;
        public Action? RequestRevertNoteTypeSelection;
        private bool _is_reverting_selection;
        private string _customer_search_text = string.Empty;
        private bool _show_customer_popup;
        private System.Windows.Threading.DispatcherTimer _customer_filter_debounce;

        public seller? selected_seller
        {
            get { return _selected_seller; }
            set
            {
                if (_is_reverting_selection) return;
                if (_selected_seller == value) return;

                if (has_pending_data)
                {
                    MessageBoxResult result = AppDialog.Show(
                        "Hay datos sin guardar en la nota actual. Si cambias de vendedora se descartarán y el stock será liberado.\n\n¿Desea continuar?",
                        "Descartar cambios",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (result != MessageBoxResult.Yes)
                    {
                        var previous = _selected_seller;
                        System.Windows.Application.Current?.Dispatcher?.InvokeAsync(() =>
                        {
                            _is_reverting_selection = true;
                            try
                            {
                                _selected_seller = null;
                                on_property_changed(nameof(selected_seller));
                                _selected_seller = previous;
                                on_property_changed(nameof(selected_seller));
                            }
                            finally
                            {
                                _is_reverting_selection = false;
                            }
                            RequestRevertSellerSelection?.Invoke();
                        }, System.Windows.Threading.DispatcherPriority.Loaded);
                        return;
                    }

                    reset_unsaved_note();
                }

                ApplySeller(value);
            }
        }

        public note_type? selected_note_type
        {
            get { return _selected_note_type; }
            set
            {
                if (_is_updating_note_types || _is_reverting_selection) return;
                if (_selected_note_type == value) return;

                if (has_pending_data)
                {
                    MessageBoxResult result = AppDialog.Show(
                        "Hay datos sin guardar en la nota actual. Si cambias el tipo de nota se descartarán y el stock será liberado.\n\n¿Desea continuar?",
                        "Descartar cambios",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (result != MessageBoxResult.Yes)
                    {
                        var previous = _selected_note_type;
                        System.Windows.Application.Current?.Dispatcher?.InvokeAsync(() =>
                        {
                            _is_reverting_selection = true;
                            try
                            {
                                _selected_note_type = null;
                                on_property_changed(nameof(selected_note_type));
                                _selected_note_type = previous;
                                on_property_changed(nameof(selected_note_type));
                            }
                            finally
                            {
                                _is_reverting_selection = false;
                            }
                            RequestRevertNoteTypeSelection?.Invoke();
                        }, System.Windows.Threading.DispatcherPriority.Loaded);
                        return;
                    }

                    reset_unsaved_note();
                }

                ApplyNoteType(value);
                if (value != null)
                {
                    filter_customers();
                    update_correlative_async();
                }
                else
                {
                    filtered_customers.Clear();
                    filtered_customers_display.Clear();
                    _selected_customer = null;
                    customer_code_text = string.Empty;
                    contact_name_text = string.Empty;
                    _customer_search_text = string.Empty;
                    show_customer_popup = false;
                    on_property_changed(nameof(selected_customer));
                    on_property_changed(nameof(customer_code_text));
                    on_property_changed(nameof(contact_name_text));
                    on_property_changed(nameof(customer_search_text));
                    note_number = string.Empty;
                }
                on_property_changed(nameof(has_selection));
            }
        }

        public bool has_selection
        {
            get { return _selected_seller != null && _selected_note_type != null; }
        }

        private void ApplyNoteType(note_type? nt)
        {
            _selected_note_type = nt;
            on_property_changed(nameof(selected_note_type));
            on_property_changed(nameof(has_promo_discount));
            on_property_changed(nameof(is_promo));
            on_property_changed(nameof(display_total_general));
            on_property_changed(nameof(promo_column_header));
            on_property_changed(nameof(document_label));
            on_property_changed(nameof(is_pro_venta));
            on_property_changed(nameof(note_accent_color));
            on_property_changed(nameof(note_soft_color));
            on_property_changed(nameof(note_payment_bg));
            on_property_changed(nameof(note_guardar_color));
            on_property_changed(nameof(payment_header_label));
            on_property_changed(nameof(payment_transfer_label));
            on_property_changed(nameof(payment_account_label));
            on_property_changed(nameof(payment_movil_bank_label));
            on_property_changed(nameof(payment_movil_phone_label));
            on_property_changed(nameof(es_nota_volumen));
            on_property_changed(nameof(volume_visibility));

            ResetPaymentDetailsToDefaults();

            if (nt == null)
            {
                header_title = BrandHeader.Title;
                conditions_text = "DESCUENTO 10% . CONTADO\nSOLO CONTRA DESPACHO";
                discount_conditions_text = "Descuento 10% SOLO\nCONTADO";
                volume_discount_percentage_text = string.Empty;
                recalculate_total();
                return;
            }

            header_title = string.IsNullOrWhiteSpace(nt.header_title) ? BrandHeader.Title : nt.header_title;
            if (!string.IsNullOrWhiteSpace(nt.conditions_template))
            {
                conditions_text = nt.conditions_template;
            }
            if (!string.IsNullOrWhiteSpace(nt.discount_conditions_template))
            {
                discount_conditions_text = nt.discount_conditions_template;
            }
            discount_percentage_text = CleanPercent(nt.default_discount_percentage);
            promo_discount_percentage_text = nt.promo_discount_percentage.HasValue ? CleanPercent(nt.promo_discount_percentage.Value) : string.Empty;
            volume_discount_percentage_text = string.Empty;

            if (is_promo)
            {
                _discount_conditions_text = string.Empty;
                on_property_changed(nameof(discount_conditions_text));
                promo_title_text = "PROMOCION";
                foreach (note_detail_row row in note_details) row.recalculate_row();
            }

            // Siempre se recalcula: al cambiar de tipo cambia el descuento de condicion y
            // el de volumen se fuerza a 0 si el tipo nuevo no es Volumen. Sin esto la
            // pantalla queda mostrando los totales del tipo anterior.
            recalculate_total();
        }

        private static string CleanPercent(decimal value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public string document_label
        {
            get { return NoteTypeCodes.is_pro_venta(_selected_note_type?.code) ? "NOTA DE DESPACHO" : "NOTA DE ENTREGA"; }
        }

        public bool is_pro_venta
        {
            get { return NoteTypeCodes.is_pro_venta(_selected_note_type?.code); }
        }

        public string note_accent_color
        {
            get { return is_pro_venta ? "#1565C0" : "#1B3A2D"; }
        }

        public string note_soft_color
        {
            get { return is_pro_venta ? "#E3F2FD" : "#F5F9F6"; }
        }

        public string note_payment_bg
        {
            get { return is_pro_venta ? "#BBDEFB" : (is_promo ? "#FFFFFF" : "#DCE6C8"); }
        }

        public string note_guardar_color
        {
            get { return is_pro_venta ? "#2196F3" : "#4CAF50"; }
        }

        public string payment_header_label
        {
            get => _payment_header_label;
            set
            {
                if (_payment_header_label == value) return;
                _payment_header_label = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        public string payment_transfer_label
        {
            get => _payment_transfer_label;
            set
            {
                if (_payment_transfer_label == value) return;
                _payment_transfer_label = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        public string payment_account_label
        {
            get => _payment_account_label;
            set
            {
                if (_payment_account_label == value) return;
                _payment_account_label = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        public string payment_movil_bank_label
        {
            get { return is_pro_venta ? "BANCO VENEZUELA" : "BANCO MERCANTIL"; }
        }

        public string payment_movil_phone_label
        {
            get => _payment_movil_phone_label;
            set
            {
                if (_payment_movil_phone_label == value) return;
                _payment_movil_phone_label = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        private string _default_payment_header = string.Empty;
        private string _default_payment_transfer = string.Empty;
        private string _default_payment_account = string.Empty;
        private string _default_payment_movil = string.Empty;

        public void ResetPaymentDetailsToDefaults()
        {
            if (is_pro_venta)
            {
                _default_payment_header = $"DATOS PARA PAGOS NOTAS DE DESPACHO {BrandHeader.Title}";
                _default_payment_transfer = "TRANSFERENCIA _ BANCO VENEZUELA  CUENTA CORRIENTE";
                _default_payment_account = "NRO DE CUENTA _ 0102-0868-84-00000-27-407  /  CEDULA – 6.266.986";
                _default_payment_movil = "BANCO VENEZUELA / NRO TELEFONO _ 0414.598.68.65  /  CEDULA – 6.266.986";
            }
            else
            {
                _default_payment_header = $"DATOS PARA PAGOS NOTAS DE ENTREGA {BrandHeader.Title}";
                _default_payment_transfer = "TRANSFERENCIA _ BANCO MERCANTIL  CUENTA CORRIENTE";
                _default_payment_account = "NRO DE CUENTA _ 0105-0120-23-11200-92426  /  CEDULA – 13.046.042";
                _default_payment_movil = "BANCO MERCANTIL / NRO TELEFONO _ 0424.496.01.02  /  CEDULA – 13.046.042";
            }

            _payment_header_label = _default_payment_header;
            _payment_transfer_label = _default_payment_transfer;
            _payment_account_label = _default_payment_account;
            _payment_movil_phone_label = _default_payment_movil;

            on_property_changed(nameof(payment_header_label));
            on_property_changed(nameof(payment_transfer_label));
            on_property_changed(nameof(payment_account_label));
            on_property_changed(nameof(payment_movil_phone_label));
            on_property_changed(nameof(has_pending_data));
        }

        public bool has_payment_details_changed
        {
            get
            {
                if (!string.Equals(_payment_header_label, _default_payment_header, StringComparison.Ordinal)) return true;
                if (!string.Equals(_payment_transfer_label, _default_payment_transfer, StringComparison.Ordinal)) return true;
                if (!string.Equals(_payment_account_label, _default_payment_account, StringComparison.Ordinal)) return true;
                if (!string.Equals(_payment_movil_phone_label, _default_payment_movil, StringComparison.Ordinal)) return true;
                return false;
            }
        }

        private static business_unit UnitOfZona(zona? z)
        {
            return z == null ? business_unit.General : BusinessUnitRules.unit_of_zone(z);
        }

        private HashSet<business_unit> allowed_note_units()
        {
            if (_selected_customer != null && _selected_customer.id_zona.HasValue)
            {
                var zona_del_cliente = _seller_assigned_zones.FirstOrDefault(z => z.id_zona == _selected_customer.id_zona.Value);
                return zona_del_cliente == null
                    ? new HashSet<business_unit>()
                    : new HashSet<business_unit> { UnitOfZona(zona_del_cliente) };
            }

            return _seller_assigned_zones.Select(UnitOfZona).ToHashSet();
        }

        private void RefreshNoteTypeOptions(bool keepSelection = false)
        {
            _is_updating_note_types = true;
            try
            {
                var previousSelection = _selected_note_type;
                note_type_options.Clear();
                if (_selected_seller != null)
                {
                    var allowed_units = allowed_note_units();

                    foreach (note_type nt in _all_note_types_cache
                        .Where(t => t.is_active)
                        .OrderBy(t => t.sort_order))
                    {
                        if (allowed_units.Contains(BusinessUnitRules.unit_of_note_type(nt.code)))
                        {
                            note_type_options.Add(nt);
                        }
                    }
                }

                if (keepSelection && previousSelection != null && note_type_options.Any(nt => nt.code == previousSelection.code))
                {
                    _selected_note_type = note_type_options.First(nt => nt.code == previousSelection.code);
                }
                else
                {
                    _selected_note_type = null;
                }

                ApplyNoteType(_selected_note_type);
            }
            finally
            {
                _is_updating_note_types = false;
            }

            on_property_changed(nameof(selected_note_type));
            on_property_changed(nameof(has_selection));
        }

        private async void ApplySeller(seller? s)
        {
            _selected_seller = s;
            on_property_changed(nameof(selected_seller));

            // Reiniciar todo al estado base
            _is_updating_note_types = true;
            try
            {
                _selected_note_type = null;
                ApplyNoteType(null);
                note_type_options.Clear();
            }
            finally
            {
                _is_updating_note_types = false;
            }

            filtered_customers.Clear();
            filtered_customers_display.Clear();
            _selected_customer = null;
            customer_code_text = string.Empty;
            contact_name_text = string.Empty;
            _customer_search_text = string.Empty;
            show_customer_popup = false;
            note_number = string.Empty;

            on_property_changed(nameof(selected_note_type));
            on_property_changed(nameof(selected_customer));
            on_property_changed(nameof(customer_code_text));
            on_property_changed(nameof(contact_name_text));
            on_property_changed(nameof(customer_search_text));
            on_property_changed(nameof(note_number));
            on_property_changed(nameof(has_selection));

            if (s != null)
            {
                int sellerId = s.id_seller;
                var assignedZones = await _seller_service.GetAssignedZonasAsync(sellerId);
                if (_selected_seller?.id_seller != sellerId) return;

                _seller_assigned_zones = assignedZones.ToList();
                RefreshNoteTypeOptions(keepSelection: false);
                filter_customers();
            }
            else
            {
                _seller_assigned_zones.Clear();
                filtered_customers.Clear();
                filtered_customers_display.Clear();
                _selected_customer = null;
                customer_code_text = string.Empty;
                contact_name_text = string.Empty;
                _customer_search_text = string.Empty;
                show_customer_popup = false;
                on_property_changed(nameof(selected_customer));
                on_property_changed(nameof(customer_code_text));
                on_property_changed(nameof(contact_name_text));
                on_property_changed(nameof(customer_search_text));
            }
        }

        private void filter_customers()
        {
            filtered_customers.Clear();

            if (_selected_seller != null && _selected_note_type != null)
            {
                var assignedZoneIds = _seller_assigned_zones.Select(z => z.id_zona).ToHashSet();
                bool isPv = NoteTypeCodes.is_pro_venta(_selected_note_type.code);

                var match = _all_customers_cache
                    .Where(c => c.id_zona.HasValue && assignedZoneIds.Contains(c.id_zona.Value))
                    .Where(c =>
                    {
                        int idZona = c.id_zona!.Value;
                        var custZona = c.zona ?? _seller_assigned_zones.FirstOrDefault(z => z.id_zona == idZona);
                        return UnitOfZona(custZona) == BusinessUnitRules.unit_of_note_type(_selected_note_type?.code);
                    })
                    .OrderBy(c => c.business_name);

                foreach (customer c in match)
                {
                    filtered_customers.Add(c);
                }
            }
            update_customer_display();

            if (_selected_customer != null && !filtered_customers.Any(c => c.id_customer == _selected_customer.id_customer))
            {
                _selected_customer = null;
                customer_code_text = string.Empty;
                contact_name_text = string.Empty;
                _customer_search_text = string.Empty;
                on_property_changed(nameof(selected_customer));
                on_property_changed(nameof(customer_code_text));
                on_property_changed(nameof(contact_name_text));
                on_property_changed(nameof(customer_search_text));
                show_customer_popup = false;
            }
            update_customer_display();
        }

        public customer? selected_customer
        {
            get { return _selected_customer; }
            set
            {
                if (_selected_customer == value) return;
                _selected_customer = value;
                RefreshNoteTypeOptions(keepSelection: true);
                if (_selected_customer != null)
                {
                    customer_code_text = _selected_customer.customer_code;
                    contact_name_text = _selected_customer.contact_name;
                    _customer_search_text = _selected_customer.business_name ?? string.Empty;
                }
                else
                {
                    customer_code_text = string.Empty;
                    contact_name_text = string.Empty;
                    _customer_search_text = string.Empty;
                }
                on_property_changed();
                on_property_changed(nameof(customer_code_text));
                on_property_changed(nameof(contact_name_text));
                on_property_changed(nameof(customer_search_text));
                on_property_changed(nameof(has_pending_data));
                update_customer_display();
                show_customer_popup = false;
            }
        }

        public string customer_search_text
        {
            get { return _customer_search_text; }
            set
            {
                if (_customer_search_text == value) return;
                _customer_search_text = value;
                on_property_changed();
                _customer_filter_debounce.Stop();
                _customer_filter_debounce.Start();
            }
        }

        public bool show_customer_popup
        {
            get { return _show_customer_popup; }
            set
            {
                if (_show_customer_popup == value) return;
                _show_customer_popup = value;
                on_property_changed();
            }
        }

        public string note_number
        {
            get { return _note_number; }
            private set
            {
                if (_note_number == value) return;
                _note_number = value;
                on_property_changed();
            }
        }

        public DateTime creation_date
        {
            get { return _creation_date; }
            set
            {
                if (_creation_date == value) return;
                _creation_date = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
                on_property_changed();

                if (_is_syncing_dates) return;

                set_credit_days(_credit_days);
            }
        }

        public DateTime due_date
        {
            get { return _due_date; }
            set
            {
                DateTime utcVal = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
                if (_due_date.Date == utcVal.Date) return;

                _due_date = utcVal;
                on_property_changed();

                if (_is_syncing_dates) return;

                try
                {
                    _is_syncing_dates = true;
                    DateTime emision = AppTimeZone.to_local(_creation_date).Date;
                    DateTime vencimiento = AppTimeZone.to_local(utcVal).Date;

                    int days = (vencimiento - emision).Days;
                    if (days < 0) days = 0;

                    _credit_days = days;
                    _credit_days_text = days.ToString();
                    on_property_changed(nameof(credit_days_text));
                    on_property_changed(nameof(credit_days_value));
                }
                finally
                {
                    _is_syncing_dates = false;
                }
            }
        }

        public decimal gross_total_usd
        {
            get { return _gross_total_usd; }
            private set
            {
                if (_gross_total_usd == value) return;
                _gross_total_usd = value;
                on_property_changed();
            }
        }

        public string discount_percentage_text
        {
            get { return _discount_percentage_text; }
            set
            {
                if (_discount_percentage_text == value) return;
                
                if (!string.IsNullOrWhiteSpace(value))
                {
                    string normalized = value.Replace(",", ".");
                    if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
                    {
                        throw new ArgumentException();
                    }
                }

                _discount_percentage_text = value;
                on_property_changed();
                recalculate_total();
            }
        }

        public decimal discount_amount
        {
            get { return _discount_amount; }
            private set
            {
                if (_discount_amount == value) return;
                _discount_amount = value;
                on_property_changed();
            }
        }

        public decimal discounted_total_usd
        {
            get { return _discounted_total_usd; }
            private set
            {
                if (_discounted_total_usd == value) return;
                _discounted_total_usd = value;
                on_property_changed();
            }
        }

        public string volume_discount_percentage_text
        {
            get { return es_nota_volumen ? _volume_discount_percentage_text : string.Empty; }
            set
            {
                // Solo VOL / VOLMAR guardan descuento por volumen. En los demas tipos el
                // renglon esta oculto, asi que cualquier porcentaje escrito se descarta.
                if (!es_nota_volumen)
                {
                    if (string.IsNullOrWhiteSpace(_volume_discount_percentage_text) && string.IsNullOrWhiteSpace(value)) return;
                    _volume_discount_percentage_text = string.Empty;
                    on_property_changed();
                    return;
                }

                if (_volume_discount_percentage_text == value) return;

                if (!string.IsNullOrWhiteSpace(value))
                {
                    string normalized = value.Replace(",", ".");
                    if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed) || parsed < 0 || parsed > 100)
                    {
                        throw new ArgumentException();
                    }
                }

                _volume_discount_percentage_text = value;
                on_property_changed();
                recalculate_total();
            }
        }

        public decimal volume_discount_amount
        {
            get { return _volume_discount_amount; }
            private set
            {
                if (_volume_discount_amount == value) return;
                _volume_discount_amount = value;
                on_property_changed();
            }
        }

        /// <summary>
        /// Total con descuento de condicion y, en notas Volumen, tambien con el de volumen.
        /// Es el mismo valor que se imprime como TOTAL CON DESCUENTO (o TOTAL CON DESCUENTO
        /// Y VOLUMEN) en el PDF, asi que la pantalla y el papel nunca se contradicen.
        /// </summary>
        public decimal total_con_descuento_volumen
        {
            get { return _total_con_descuento_volumen; }
            private set
            {
                if (_total_con_descuento_volumen == value) return;
                _total_con_descuento_volumen = value;
                on_property_changed();
            }
        }

        /// <summary>
        /// Total a credito con solo el descuento de volumen, sin el de condicion. Solo se
        /// muestra en notas Volumen.
        /// </summary>
        public decimal total_credito_volumen
        {
            get { return _total_credito_volumen; }
            private set
            {
                if (_total_credito_volumen == value) return;
                _total_credito_volumen = value;
                on_property_changed();
            }
        }

        public decimal total_amount_usd
        {
            get { return _total_amount_usd; }
            private set
            {
                if (_total_amount_usd == value) return;
                _total_amount_usd = value;
                on_property_changed();
            }
        }

        public decimal display_total_general
        {
            get { return has_promo_discount ? discounted_total_usd : gross_total_usd; }
        }

        public bool is_promo
        {
            get { return has_promo_discount; }
        }

        public string promo_column_header
        {
            get
            {
                decimal pct = 0;
                if (has_promo_discount)
                {
                    string normalized = string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", ".");
                    if (decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed)) pct = parsed;
                }
                return $"Descuento {CleanPercent(pct)}%";
            }
        }

        public string header_title
        {
            get { return _header_title; }
            set
            {
                if (_header_title == value) return;
                _header_title = value;
                on_property_changed();
            }
        }

        public string promo_discount_percentage_text
        {
            get { return _promo_discount_percentage_text; }
            set
            {
                if (_promo_discount_percentage_text == value) return;

                if (!string.IsNullOrWhiteSpace(value))
                {
                    string normalized = value.Replace(",", ".");
                    if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed) || parsed < 0 || parsed > 100)
                    {
                        throw new ArgumentException();
                    }
                }

                _promo_discount_percentage_text = value;
                on_property_changed();
                foreach (note_detail_row row in note_details) row.recalculate_row();
                on_property_changed(nameof(promo_column_header));
                recalculate_total();
            }
        }

        public decimal promo_discount_amount
        {
            get { return _promo_discount_amount; }
            private set
            {
                if (_promo_discount_amount == value) return;
                _promo_discount_amount = value;
                on_property_changed();
            }
        }

        public bool has_promo_discount
        {
            get { return _selected_note_type != null && string.Equals(_selected_note_type.calculation_type, "promo", StringComparison.OrdinalIgnoreCase); }
        }

        public string conditions_text
        {
            get { return _conditions_text; }
            set
            {
                if (_conditions_text == value) return;
                if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException();
                _conditions_text = value;
                on_property_changed();
            }
        }

        public string discount_conditions_text
        {
            get { return _discount_conditions_text; }
            set
            {
                if (_discount_conditions_text == value) return;
                if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException();
                _discount_conditions_text = value;
                on_property_changed();
            }
        }

        /// <summary>
        /// Campo de credito: solo la cantidad de dias (21). La fecha de vencimiento se
        /// calcula sola como emision + dias, asi que no hay nada mas que escribir.
        /// </summary>
        public string credit_days_text
        {
            get { return _credit_days_text; }
            set
            {
                // La UI ya filtra los no-digitos; esto cubre pegado desde el portapapeles.
                string input = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
                if (_credit_days_text == input) return;

                _credit_days_text = input;
                on_property_changed();

                if (_is_syncing_dates) return;

                set_credit_days(int.TryParse(input, out int days) ? days : 0);
            }
        }

        /// <summary>
        /// Valor del campo de credito tal como va al PDF: "21 DIAS", con el rotulo
        /// CREDITO que arma la plantilla.
        /// </summary>
        public string credit_days_value
        {
            get { return $"{_credit_days} DIAS"; }
        }

        private void set_credit_days(int days)
        {
            if (days < 0) days = 0;

            _credit_days = days;
            on_property_changed(nameof(credit_days_value));

            try
            {
                _is_syncing_dates = true;
                DateTime emision = AppTimeZone.to_local(_creation_date).Date;
                _due_date = emision.AddDays(days).ToUniversalTime();
                on_property_changed(nameof(due_date));
            }
            finally
            {
                _is_syncing_dates = false;
            }
        }

        public string promo_title_text
        {
            get { return _promo_title_text; }
            set
            {
                if (_promo_title_text == value) return;
                _promo_title_text = value;
                on_property_changed();
            }
        }

        public string customer_code_text
        {
            get { return _customer_code_text; }
            set
            {
                if (_customer_code_text == value) return;
                _customer_code_text = value;
                on_property_changed();
            }
        }

        public string contact_name_text
        {
            get { return _contact_name_text; }
            set
            {
                if (_contact_name_text == value) return;
                _contact_name_text = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        public string observations_text
        {
            get { return _observations_text; }
            set
            {
                if (_observations_text == value) return;
                _observations_text = value;
                on_property_changed();
                on_property_changed(nameof(has_pending_data));
            }
        }

        public DeliveryNotesViewModel(
            IDeliveryNoteService delivery_note_service,
            ICustomerService customer_service,
            IInventoryService inventory_service,
            IGenericRepository<seller> seller_repository,
            IGenericRepository<note_type> note_type_repository,
            ISellerService seller_service)
        {
            if (delivery_note_service == null) throw new ArgumentNullException(nameof(delivery_note_service));
            if (customer_service == null) throw new ArgumentNullException(nameof(customer_service));
            if (inventory_service == null) throw new ArgumentNullException(nameof(inventory_service));
            if (seller_repository == null) throw new ArgumentNullException(nameof(seller_repository));
            if (note_type_repository == null) throw new ArgumentNullException(nameof(note_type_repository));
            if (seller_service == null) throw new ArgumentNullException(nameof(seller_service));

            _delivery_note_service = delivery_note_service;
            _customer_service = customer_service;
            _inventory_service = inventory_service;
            _seller_repository = seller_repository;
            _note_type_repository = note_type_repository;
            _seller_service = seller_service;
            try
            {
                _price_list_service = (System.Windows.Application.Current as App)?.GetServiceProvider()?.GetService(typeof(IPriceListService)) as IPriceListService;
            }
            catch
            {
                _price_list_service = null;
            }

            _all_customers_cache = new List<customer>();
            _all_note_types_cache = new List<note_type>();
            sellers = new ObservableCollection<seller>();
            note_type_options = new ObservableCollection<note_type>();
            filtered_customers = new ObservableCollection<customer>();
            filtered_customers_display = new ObservableCollection<customer>();
            all_items = new ObservableCollection<billable_item>();
            note_details = new ObservableCollection<note_detail_row>();

            add_item_command = new RelayCommand(execute_add_item);
            remove_item_command = new RelayCommand(execute_remove_item);
            save_note_command = new RelayCommand(execute_save_note, _ => !_is_saving_note);
            reset_payment_details_command = new RelayCommand(_ => ResetPaymentDetailsToDefaults());
            select_customer_command = new RelayCommand(execute_select_customer);
            toggle_customer_popup_command = new RelayCommand(execute_toggle_customer_popup);

            ResetPaymentDetailsToDefaults();

            _customer_filter_debounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _customer_filter_debounce.Tick += (s, e) =>
            {
                _customer_filter_debounce.Stop();
                update_customer_display();
                update_customer_popup();
            };

            AppDataEvents.CatalogsChanged += () =>
            {
                System.Windows.Application.Current?.Dispatcher?.InvokeAsync(refresh_data);
            };

            load_initial_data_async();
        }

        public async void refresh_data()
        {
            if (_is_loading) return;
            _is_loading = true;
            try
            {
                if (_price_list_service != null)
                {
                    try
                    {
                        _active_price_lists.Clear();
                        var principal = await _price_list_service.GetPrincipalAsync();
                        _principal_price_list_name = principal.name;
                        var pls = await _price_list_service.GetActiveAsync();
                        foreach (var pl in pls.OrderBy(x => x.sort_order).ThenBy(x => x.name))
                            _active_price_lists.Add(pl);
                        _all_product_own_prices = await _price_list_service.GetAllOwnPricesAsync();
                    }
                    catch
                    {
                        _active_price_lists.Clear();
                        _all_product_own_prices = new Dictionary<int, Dictionary<int, decimal>>();
                    }
                }
                else
                {
                    _active_price_lists.Clear();
                    _all_product_own_prices = new Dictionary<int, Dictionary<int, decimal>>();
                }

                note_price_lists.Clear();
                note_price_lists.Add(new note_price_list_option { id_price_list = null, name = _principal_price_list_name });
                foreach (var pl in _active_price_lists)
                {
                    note_price_lists.Add(new note_price_list_option { id_price_list = pl.id_price_list, name = pl.name });
                }
                _selected_note_price_list = note_price_lists.FirstOrDefault();
                on_property_changed(nameof(selected_note_price_list));

                var db_customers = await _customer_service.GetVisibleCustomersAsync();
                _all_customers_cache.Clear();
                foreach (customer c in db_customers) _all_customers_cache.Add(c);

                var db_sellers = await _seller_service.GetAllActiveAsync();
                sellers.Clear();
                foreach (seller s in db_sellers) sellers.Add(s);

                var db_note_types = await _note_type_repository.get_all_async();
                _all_note_types_cache.Clear();
                foreach (note_type nt in db_note_types) _all_note_types_cache.Add(nt);

                if (_selected_seller != null)
                {
                    seller? reconnected = sellers.FirstOrDefault(s => s.id_seller == _selected_seller.id_seller);
                    _selected_seller = reconnected ?? _selected_seller;
                    on_property_changed(nameof(selected_seller));

                    var assignedZones = await _seller_service.GetAssignedZonasAsync(_selected_seller.id_seller);
                    _seller_assigned_zones = assignedZones.ToList();
                }
                else
                {
                    _seller_assigned_zones.Clear();
                }

                RefreshNoteTypeOptions();
                filter_customers();

                all_items.Clear();
                IEnumerable<promotion> db_promotions = await _inventory_service.get_all_promotions_async();
                foreach (promotion pr in db_promotions)
                {
                    if (pr.items == null || !pr.items.Any()) continue;
                    if (pr.items.Any(i => i.product == null || i.quantity_required <= 0)) continue;

                    int promo_stock = int.MaxValue;
                    foreach (var item in pr.items)
                    {
                        int max_combos = item.product!.stock_quantity / item.quantity_required;
                        if (max_combos < promo_stock) promo_stock = max_combos;
                    }
                    all_items.Add(new billable_item {
                        id_promotion = pr.id_promotion,
                        code = pr.promotion_code,
                        name = pr.name,
                        category = string.IsNullOrWhiteSpace(pr.category) ? "PROMOCION" : pr.category,
                        unit_price_usd = pr.unit_price_usd,
                        available_stock = promo_stock == int.MaxValue ? 0 : promo_stock,
                        price_by_list = new Dictionary<int, decimal>()
                    });
                }

                IEnumerable<product> db_products = await _inventory_service.get_all_products_async();
                foreach (product p in db_products)
                {
                    Dictionary<int, decimal> priceByList = new Dictionary<int, decimal>();
                    if (_all_product_own_prices.TryGetValue(p.id_product, out var ownPrices))
                    {
                        foreach (var kv in ownPrices)
                            priceByList[kv.Key] = kv.Value;
                    }

                    all_items.Add(new billable_item {
                        id_product = p.id_product,
                        code = p.product_code,
                        name = p.name,
                        category = p.category ?? string.Empty,
                        unit_price_usd = p.unit_price_usd,
                        available_stock = p.stock_quantity,
                        price_by_list = priceByList
                    });
                }

                foreach (note_detail_row row in note_details)
                {
                    row.refresh_available_items();
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("refresh_data failed", ex);
                AppDialog.Show($"Error al cargar datos: {ErrorText.Get(ex)}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                _is_loading = false;
            }
        }

        private void execute_select_customer(object? parameter)
        {
            if (parameter is customer c)
            {
                selected_customer = c;
                _customer_search_text = c.business_name ?? string.Empty;
                on_property_changed(nameof(customer_search_text));
                show_customer_popup = false;
            }
        }

        private void execute_toggle_customer_popup(object? parameter)
        {
            _customer_filter_debounce.Stop();
            _customer_search_text = string.Empty;
            on_property_changed(nameof(customer_search_text));
            update_customer_display();
            show_customer_popup = filtered_customers_display.Count > 0 && !show_customer_popup ? true : !show_customer_popup;
            if (filtered_customers_display.Count == 0) show_customer_popup = false;
        }

        private void update_customer_display()
        {
            filtered_customers_display.Clear();
            string search = _customer_search_text ?? string.Empty;
            foreach (var c in filtered_customers)
            {
                if (string.IsNullOrWhiteSpace(search))
                {
                    filtered_customers_display.Add(c);
                    continue;
                }
                if (c.business_name != null && c.business_name.Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    filtered_customers_display.Add(c);
                }
            }
        }

        private void update_customer_popup()
        {
            bool has = filtered_customers_display.Count > 0;
            bool filled = !string.IsNullOrWhiteSpace(_customer_search_text);
            show_customer_popup = filled && has;
        }

        private void load_initial_data_async()
        {
            refresh_data();
        }

        private async void update_correlative_async()
        {
            int request_id = ++_correlative_request_id;

            if (_selected_seller == null || _selected_note_type == null)
            {
                note_number = string.Empty;
                return;
            }

            int seller_id = _selected_seller.id_seller;

            try
            {
                string next_number = await _delivery_note_service.generate_correlative_async(seller_id);
                if (request_id == _correlative_request_id)
                {
                    note_number = next_number;
                }
            }
            catch (Exception ex)
            {
                if (request_id == _correlative_request_id)
                {
                    note_number = string.Empty;
                    AppDialog.Show(ErrorText.Get(ex, "Calculo del correlativo"), "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        private const int MAX_NOTE_ITEMS = 20;

        private void execute_add_item(object? parameter)
        {
            try
            {
                if (note_details.Count >= MAX_NOTE_ITEMS)
                {
                    AppDialog.Show($"La nota de entrega solo puede tener un maximo de {MAX_NOTE_ITEMS} items.", "Limite", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                    return;
                }
                note_detail_row new_row = new note_detail_row(all_items, note_details, _active_price_lists, _principal_price_list_name);
                new_row.on_subtotal_changed = recalculate_total;
                new_row.is_promo_provider = () => has_promo_discount;
                new_row.promo_percentage_provider = () =>
                {
                    string normalized = string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", ".");
                    if (decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed)) return parsed;
                    return 0;
                };
                if (_selected_note_price_list != null)
                {
                    new_row.selected_price_list_id = _selected_note_price_list.id_price_list;
                }
                note_details.Add(new_row);
            }
            catch (Exception ex)
            {
                AppDialog.Show($"Error al agregar item: {ErrorText.Get(ex)}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private void execute_remove_item(object? parameter)
        {
            if (parameter is note_detail_row row)
            {
                row.on_subtotal_changed = null;
                note_details.Remove(row);
                recalculate_total();
            }
        }

        private void recalculate_total()
        {
            if (has_promo_discount)
            {
                decimal full = 0;
                foreach (note_detail_row row in note_details)
                {
                    full += row.quantity * row.unit_price_usd;
                }
                gross_total_usd = full;

                string normalized_promo = string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", ".");
                decimal promo_pct_value = 0;
                if (decimal.TryParse(normalized_promo, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed_promo_pct))
                {
                    promo_pct_value = parsed_promo_pct;
                }
                decimal promo_amt = full * (promo_pct_value / 100m);
                promo_discount_amount = promo_amt;
                discount_amount = 0;
                volume_discount_amount = 0;
                discounted_total_usd = full - promo_amt;
                total_amount_usd = discounted_total_usd;
                // Las notas de promocion no muestran el bloque de volumen ni los totales de
                // credito, pero se limpian para que al cambiar de tipo no queden restos.
                total_con_descuento_volumen = discounted_total_usd;
                total_credito_volumen = gross_total_usd;
                on_property_changed(nameof(display_total_general));
                return;
            }

            decimal sum = 0;
            foreach (note_detail_row row in note_details)
            {
                sum += row.subtotal_usd;
            }
            gross_total_usd = sum;

            decimal running = gross_total_usd;

            decimal promo_pct = 0;
            if (has_promo_discount)
            {
                string normalized_promo = string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", ".");
                if (decimal.TryParse(normalized_promo, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed_promo))
                {
                    promo_pct = parsed_promo;
                }
            }
            promo_discount_amount = running * (promo_pct / 100m);
            running -= promo_discount_amount;

            string normalized_discount = string.IsNullOrWhiteSpace(_discount_percentage_text) ? "0" : _discount_percentage_text.Replace(",", ".");
            decimal parsed_discount = decimal.TryParse(normalized_discount, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed_discount_value)
                ? parsed_discount_value
                : 0;

            // El descuento por volumen solo existe en VOL / VOLMAR. En el resto de tipos queda en 0.
            decimal vol_pct = parsed_volume_percentage();

            // Condicion y volumen se SUMAN sobre la misma base (10% + 5% = 15%), no en cascada.
            var discount_result = NinOS.Domain.note_discount_calculator.calculate(running, parsed_discount, vol_pct);
            discount_amount = discount_result.condition_amount;
            volume_discount_amount = discount_result.volume_amount;
            discounted_total_usd = running - discount_amount;
            running = discount_result.total_amount_usd;

            total_amount_usd = running;

            // Los 3 totales que salen en el PDF:
            //   TOTAL A CREDITO                     = bruto                     -> 1.000,00
            //   TOTAL CON DESCUENTO [Y VOLUMEN]      = bruto - condicion - volumen -> 850,00
            //   TOTAL CREDITO C/ VOLUMEN             = bruto - volumen           ->   950,00
            //Se asignan por las propiedades para que la pantalla se actualice sola.
            total_con_descuento_volumen = running;
            total_credito_volumen = gross_total_usd - (gross_total_usd * (vol_pct / 100m));

            on_property_changed(nameof(display_total_general));
        }

        private note_print_dto build_preview_dto()
        {
            note_print_dto dto = new note_print_dto
            {
                note_number = _note_number,
                creation_date = AppTimeZone.to_local(_creation_date),
                due_date = AppTimeZone.to_local(_due_date),
                gross_total_usd = gross_total_usd,
                discount_percentage = string.IsNullOrWhiteSpace(_discount_percentage_text) ? 0 : (decimal.TryParse(_discount_percentage_text.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dp) ? dp : 0),
                discount_amount = discount_amount,
                total_amount_usd = total_amount_usd,
                seller_name = _selected_seller?.full_name ?? string.Empty,
                customer_code = customer_code_text,
                customer_business_name = _selected_customer?.business_name ?? string.Empty,
                customer_rif = _selected_customer?.rif ?? string.Empty,
                customer_phone = _selected_customer?.phone_number ?? string.Empty,
                customer_contact = _contact_name_text,
                credit_days_text = credit_days_value,
                customer_delivery_address = _selected_customer?.effective_delivery_address ?? string.Empty,
                fiscal_address = _selected_customer?.fiscal_address ?? string.Empty,
                conditions_text = _conditions_text,
                discount_conditions_text = _discount_conditions_text,
                payment_header_text = _payment_header_label,
                payment_transfer_text = _payment_transfer_label,
                payment_account_text = _payment_account_label,
                payment_movil_text = _payment_movil_phone_label,
                promo_banner_text = has_promo_discount ? "PROMOCION" : string.Empty,
                company_name = BrandHeader.Title,
                header_title = string.IsNullOrWhiteSpace(_header_title) ? BrandHeader.Title : _header_title,
                promo_discount_percentage = has_promo_discount && decimal.TryParse(string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed_promo) ? parsed_promo : null,
                promo_discount_amount = promo_discount_amount,
                volume_discount_percentage = parsed_volume_percentage(),
                volume_discount_amount = volume_discount_amount,
                es_volumen = es_nota_volumen,
                total_con_descuento_volumen = _total_con_descuento_volumen,
                total_credito_volumen = _total_credito_volumen,
                discounted_total_usd = discounted_total_usd,
                document_label = document_label,
                is_pro_venta = NoteTypeCodes.is_pro_venta(_selected_note_type?.code),
                is_vesupronta = NoteTypeCodes.is_vesupronta(_selected_note_type?.code),
                is_promo = has_promo_discount,
                accent_color = NoteTypeCodes.is_pro_venta(_selected_note_type?.code) ? "#1565C0" : "#1B3A2D",
                accent_soft_color = NoteTypeCodes.is_pro_venta(_selected_note_type?.code) ? "#E3F2FD" : "#F0F4EC"
            };

            foreach (note_detail_row row in note_details)
            {
                if (row.selected_item == null) continue;
                dto.details.Add(new note_detail_print_dto
                {
                    code = row.selected_item.code,
                    name = row.selected_item.name,
                    quantity = row.quantity,
                    unit_price_usd = row.unit_price_usd,
                    promo_price_usd = row.promo_price_usd,
                    discount_usd = row.promo_discount_per_unit_usd,
                    subtotal_usd = row.subtotal_usd
                });
            }

            return dto;
        }

        private async void execute_save_note(object? parameter)
        {
            if (_is_saving_note) return;
            _is_saving_note = true;
            (save_note_command as RelayCommand)?.RaiseCanExecuteChanged();
            try
            {
                if (_selected_seller == null) throw new InvalidOperationException("Tienes que llenar los campos obligatorios.");
                if (_selected_customer == null) throw new InvalidOperationException("Tienes que llenar los campos obligatorios.");
                if (_selected_note_type == null) throw new InvalidOperationException("Tienes que seleccionar un tipo de nota.");

                var assignedZones = (await _seller_service.GetAssignedZonasAsync(_selected_seller.id_seller)).ToList();
                var assignedZoneIds = assignedZones.Select(z => z.id_zona).ToHashSet();
                if (!_selected_customer.id_zona.HasValue || !assignedZoneIds.Contains(_selected_customer.id_zona.Value))
                {
                    throw new InvalidOperationException($"El cliente seleccionado no pertenece a las zonas asignadas al vendedor {_selected_seller.full_name}.");
                }

                var custZona = _selected_customer.zona ?? assignedZones.FirstOrDefault(z => z.id_zona == _selected_customer.id_zona);
                business_unit unidad_de_zona = UnitOfZona(custZona);
                business_unit unidad_de_nota = BusinessUnitRules.unit_of_note_type(_selected_note_type.code);

                if (unidad_de_nota == business_unit.ProVenta && unidad_de_zona != business_unit.ProVenta)
                {
                    throw new InvalidOperationException($"Las notas Pro Venta solo se pueden emitir para zonas configuradas en modalidad Pro Venta.");
                }
                if (unidad_de_nota != business_unit.ProVenta && unidad_de_zona == business_unit.ProVenta)
                {
                    throw new InvalidOperationException($"La zona de este cliente ({custZona?.name ?? ""}) trabaja en modalidad Pro Venta y solo admite notas Pro Venta.");
                }
                if (unidad_de_nota != unidad_de_zona)
                {
                    AppLog.Warn($"Nota rechazada: empresa de la nota {unidad_de_nota} distinta de la zona del cliente {unidad_de_zona}.");
                    throw new InvalidOperationException("El tipo de nota no corresponde a la empresa de la zona de este cliente.");
                }

                if (note_details.Count == 0) throw new InvalidOperationException("Tienes que llenar los campos obligatorios.");
                if (note_details.Count > MAX_NOTE_ITEMS) throw new InvalidOperationException($"La nota de entrega no puede tener mas de {MAX_NOTE_ITEMS} items.");
                if (!is_promo && string.IsNullOrWhiteSpace(_credit_days_text)) throw new InvalidOperationException("Tienes que llenar los dias de credito.");
                if (_due_date.Date < _creation_date.Date) throw new InvalidOperationException("La fecha de vencimiento es invalida.");
                if (string.IsNullOrWhiteSpace(_conditions_text)) throw new InvalidOperationException("Tienes que llenar los campos obligatorios.");
                if (!has_promo_discount && string.IsNullOrWhiteSpace(_discount_conditions_text)) throw new InvalidOperationException("Tienes que llenar los campos obligatorios.");
                decimal validated_discount = decimal.TryParse(string.IsNullOrWhiteSpace(_discount_percentage_text) ? "0" : _discount_percentage_text.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed_discount)
                    ? parsed_discount
                    : -1;
                if (validated_discount < 0 || validated_discount > 100)
                    throw new InvalidOperationException("El porcentaje de descuento debe estar entre 0 y 100.");

                for (int i = 0; i < note_details.Count; i++)
                {
                    note_detail_row row = note_details[i];
                    if (row.selected_item == null) throw new InvalidOperationException("Hay un renglon sin producto seleccionado.");
                    if (row.quantity <= 0) throw new InvalidOperationException($"La cantidad de '{row.selected_item.name}' debe ser mayor a 0.");

                    for (int j = 0; j < note_details.Count; j++)
                    {
                        if (i == j) continue;
                        if (note_details[j].selected_item != null && row.SameItem(row.selected_item, note_details[j].selected_item))
                        {
                            throw new InvalidOperationException($"El articulo '{row.selected_item.name}' esta repetido en la nota. Cada producto solo puede aparecer una vez.");
                        }
                    }


                }

                note_print_dto preview = build_preview_dto();
                NinOS.UI.Views.NotePreviewWindow preview_window = new NinOS.UI.Views.NotePreviewWindow(preview) { Owner = System.Windows.Application.Current?.MainWindow };
                preview_window.ShowDialog();

                if (!preview_window.Confirmed) return;
                bool generate_pdf = preview_window.PdfRequested;
                bool generate_excel = preview_window.ExcelRequested;

                string initial_status = _total_amount_usd <= 0 ? "Pagada" : "Pendiente";
                delivery_note new_note = new delivery_note(
                    _note_number,
                    _creation_date,
                    _selected_seller.id_seller,
                    _selected_customer.id_customer,
                    _total_amount_usd,
                    initial_status,
                    _total_amount_usd
                );
                decimal cond_pct = string.IsNullOrWhiteSpace(_discount_percentage_text) ? 0
                    : (decimal.TryParse(_discount_percentage_text.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dp) ? dp : 0);
                decimal vol_pct = parsed_volume_percentage();

                new_note.note_type_id = _selected_note_type?.id_note_type;
                new_note.promo_banner = has_promo_discount ? "PROMOCION" : null;
                new_note.promo_discount_percentage = has_promo_discount && decimal.TryParse(string.IsNullOrWhiteSpace(_promo_discount_percentage_text) ? "0" : _promo_discount_percentage_text.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal pp) ? pp : null;

                // CxC trabaja un único DCTO; el detalle separado (condición + volumen) queda congelado para el PDF.
                new_note.discount_percentage = cond_pct + vol_pct;
                new_note.volume_discount_percentage = null;
                new_note.original_discount_percentage = cond_pct;
                new_note.original_volume_discount_percentage = vol_pct;

                // Dias de credito, vencimiento y textos de condiciones se congelan en la nota.
                // Antes solo vivian en la pantalla, asi que al reimprimir desde CxC salian con
                // los valores por defecto (21 dias y el texto de la plantilla) en vez de los
                // que se escribieron al emitirla.
                new_note.credit_days = _credit_days;
                new_note.due_date = _due_date;
                new_note.conditions_text = _conditions_text;
                new_note.discount_conditions_text = _discount_conditions_text;
                new_note.payment_header_text = _payment_header_label;
                new_note.payment_transfer_text = _payment_transfer_label;
                new_note.payment_account_text = _payment_account_label;
                new_note.payment_movil_text = _payment_movil_phone_label;
                if (!string.IsNullOrWhiteSpace(_observations_text))
                {
                    new_note.cxc_observations = _observations_text.Trim();
                    new_note.sales_observations = _observations_text.Trim();
                }

                List<note_detail> domain_details = new List<note_detail>();
                foreach (note_detail_row row in note_details)
                {
                    if (row.selected_item == null) throw new InvalidOperationException("Renglon invalido: Debe seleccionar un producto o promocion.");
                    if (row.quantity <= 0) throw new InvalidOperationException("La cantidad debe ser mayor a 0.");
                    
                    int? id_product = null;
                    int? id_promotion = null;
                    
                    if (row.selected_item.id_product > 0)
                    {
                        id_product = row.selected_item.id_product;
                    }
                    else if (row.selected_item.id_promotion > 0)
                    {
                        id_promotion = row.selected_item.id_promotion;
                    }
                    else
                    {
                        throw new InvalidOperationException("El item seleccionado no tiene producto ni promocion asociada.");
                    }
                    
                    decimal precio_a_guardar = precio_renglon_a_guardar.calcular(
                        row.is_promo_mode, row.quantity, row.unit_price_usd, row.promo_price_usd, row.subtotal_usd);
                    if (precio_a_guardar != row.unit_price_usd)
                    {
                        AppLog.Info($"Renglon con precio especial: se guarda {precio_a_guardar} en vez del precio de lista {row.unit_price_usd}.");
                    }

                    var nd = new note_detail(
                        0,
                        id_product,
                        id_promotion,
                        row.quantity,
                        precio_a_guardar,
                        row.subtotal_usd
                    );
                    nd.id_price_list = row.selected_price_list_id;
                    domain_details.Add(nd);
                }

                string previewed_note_number = _note_number;

                int save_attempts = 0;
                bool confirmar_relacion_pagada = false;
                while (true)
                {
                    save_attempts++;
                    try
                    {
                        await _delivery_note_service.create_delivery_note_async(new_note, domain_details, build_preview_dto(), confirmar_relacion_pagada);
                        break;
                    }
                    catch (relacion_pagada_exception) when (!confirmar_relacion_pagada)
                    {
                        MessageBoxResult respuesta = AppDialog.Show(
                            $"La relación de esa semana ya está pagada.\n\nSi guarda esta nota, la relación vuelve a quedar pendiente con el monto de la nota.\n\n¿Desea guardarla de todas formas?",
                            "Relación pagada",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        if (respuesta != MessageBoxResult.Yes) return;
                        confirmar_relacion_pagada = true;
                    }
                    catch (InvalidOperationException ex) when (ex.Message.IndexOf("correlativo", StringComparison.OrdinalIgnoreCase) >= 0 && save_attempts <= 3)
                    {
                        string regenerated = await _delivery_note_service.generate_correlative_async(_selected_seller.id_seller);
                        new_note.note_number = regenerated;
                        note_number = regenerated;
                    }
                }

                bool note_number_changed = !string.Equals(previewed_note_number, new_note.note_number, StringComparison.OrdinalIgnoreCase);
                preview = build_preview_dto();

                note_details.Clear();
                discount_percentage_text = "0";
                promo_discount_percentage_text = (has_promo_discount && _selected_note_type?.promo_discount_percentage != null)
                    ? CleanPercent(_selected_note_type.promo_discount_percentage.Value)
                    : string.Empty;
                volume_discount_percentage_text = string.Empty;
                customer_code_text = string.Empty;
                contact_name_text = string.Empty;
                observations_text = string.Empty;
                _selected_customer = null;
                on_property_changed(nameof(selected_customer));
                on_property_changed(nameof(customer_code_text));
                creation_date = DateTime.Now;
                credit_days_text = "21";
                selected_note_price_list = note_price_lists.FirstOrDefault();
                ResetPaymentDetailsToDefaults();
                recalculate_total();
                update_correlative_async();
                OnNoteSaved?.Invoke();

                if (generate_pdf)
                    NinOS.UI.Common.NotePdfGenerator.generate(preview);
                if (generate_excel)
                    NinOS.UI.Common.NoteExcelExporter.export(preview);

                string saved_message = $"Nota guardada exitosamente con el numero {preview.note_number}.";
                if (note_number_changed)
                    saved_message += $"\n\nEl numero cambio de {previewed_note_number} a {preview.note_number} porque otra persona lo tomo primero.";

                AppDialog.Show(saved_message, "Exito", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppDialog.Show($"Error al guardar nota: {ErrorText.Get(ex)}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                _is_saving_note = false;
                (save_note_command as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }

        public bool has_pending_data
        {
            get
            {
                if (note_details.Count > 0) return true;
                if (!string.IsNullOrWhiteSpace(customer_code_text)) return true;
                if (!string.IsNullOrWhiteSpace(contact_name_text)) return true;
                if (!string.IsNullOrWhiteSpace(observations_text)) return true;
                if (has_payment_details_changed) return true;
                return false;
            }
        }

        public void reset_unsaved_note()
        {
            foreach (note_detail_row row in note_details)
            {
                row.on_subtotal_changed = null;
            }
            note_details.Clear();
            discount_percentage_text = "0";
            promo_discount_percentage_text = (has_promo_discount && _selected_note_type?.promo_discount_percentage != null)
                ? CleanPercent(_selected_note_type.promo_discount_percentage.Value)
                : string.Empty;
            volume_discount_percentage_text = string.Empty;
            customer_code_text = string.Empty;
            contact_name_text = string.Empty;
            observations_text = string.Empty;
            _selected_customer = null;
            selected_note_price_list = note_price_lists.FirstOrDefault();
            on_property_changed(nameof(selected_customer));
            on_property_changed(nameof(customer_code_text));
            creation_date = DateTime.Now;
            credit_days_text = "21";
            _promo_title_text = "PROMOCIÓN";
            on_property_changed(nameof(promo_title_text));
            ResetPaymentDetailsToDefaults();
            recalculate_total();
            on_property_changed(nameof(display_total_general));
            update_correlative_async();
        }
    }
}