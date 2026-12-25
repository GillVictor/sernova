import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/domain/country.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/field_label.dart';
import '../../../shared/widgets/location_picker_sheet.dart';
import '../../../shared/widgets/sheet_result.dart';
import '../../account/data/account_repository.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/enums.dart';
import '../../catalog/domain/offer_models.dart';
import '../../catalog/presentation/categories_picker_sheet.dart';
import '../data/provider_repository.dart';
import '../domain/provider_activation.dart';
import '../domain/provider_models.dart';
import 'profile_controller.dart';
import 'verification_request_sheet.dart';
import 'widgets/provider_header.dart';

/// "Mon profil professionnel" (UC02, EP-014/015/018). The location picker uses
/// the public EP-023 through [catalog].
class ProviderProfilePage extends StatefulWidget {
  const ProviderProfilePage({
    super.key,
    required this.provider,
    required this.account,
    required this.catalog,
    this.countryCode = 'CG',
    this.fileSource,
  });

  final ProviderRepository provider;
  final AccountRepository account;
  final CatalogRepository catalog;
  final String countryCode;

  /// Where the proof file comes from (EP-024 + EP-017, D36). The request
  /// buttons are hidden while null.
  final FileSource? fileSource;

  @override
  State<ProviderProfilePage> createState() => _ProviderProfilePageState();
}

class _ProviderProfilePageState extends State<ProviderProfilePage> {
  late final ProfileController _c = ProfileController(provider: widget.provider, account: widget.account);
  final _name = TextEditingController();
  final _description = TextEditingController();
  final _portfolio = TextEditingController();
  final _video = TextEditingController();
  final _momoNumber = TextEditingController();
  String? _momoOperator;
  LocationSuggestion? _location;
  CoverageMode? _coverage;
  final _radius = TextEditingController();
  bool _filled = false;

  @override
  void initState() {
    super.initState();
    _c.addListener(_fillOnce);
    _c.load();
  }

  /// Copies the loaded profile into the fields, once.
  void _fillOnce() {
    final p = _c.profile;
    if (_filled || p == null) return;
    _filled = true;
    _name.text = p.businessName;
    _description.text = p.description;
    _portfolio.text = p.portfolioUrl ?? '';
    _video.text = p.videoUrl ?? '';
    _momoNumber.text = p.mobileMoneyNumber ?? '';
    _radius.text = p.radiusKm?.toString() ?? '';
    setState(() {
      _location = p.workLocation;
      _coverage = p.coverageMode == CoverageMode.unknown ? null : p.coverageMode;
      _momoOperator = p.mobileMoneyOperator;
    });
  }

  Future<void> _requestVerification(VerificationType type) async {
    final files = widget.fileSource;
    if (files == null) return;
    final messenger = ScaffoldMessenger.of(context);
    final sent = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => VerificationRequestSheet(provider: widget.provider, files: files, type: type),
    );
    if (!mounted) return;
    // Even when dismissed or refused: a pending request may already exist.
    await _c.reloadVerifications();
    if (sent == true) {
      messenger.showSnackBar(SnackBar(
        content: Text(Strings.t('provider.profile.verification.request.sent')),
      ));
    }
  }

  Future<void> _pickServices() async {
    final current = _c.profile?.services ?? const [];
    final picked = await showModalBottomSheet<List<CategoryNode>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => CategoriesPickerSheet(
        catalog: widget.catalog,
        initial: [for (final d in current) CategoryNode(id: d.id, name: d.name)],
        title: Strings.t('provider.profile.fields.services.sheetTitle'),
        help: Strings.t('provider.profile.fields.services.help'),
        doneLabel: Strings.t('provider.profile.fields.services.done'),
        max: ProfileController.maxServices,
      ),
    );
    if (picked == null) return;
    await _c.saveServices([for (final n in picked) CategoryRef(id: n.id, name: n.name)]);
  }

  @override
  void dispose() {
    _c.removeListener(_fillOnce);
    _c.dispose();
    _name.dispose();
    _description.dispose();
    _portfolio.dispose();
    _momoNumber.dispose();
    _radius.dispose();
    _video.dispose();
    super.dispose();
  }

  Future<void> _pickLocation() async {
    final r = await showModalBottomSheet<SheetResult<LocationSuggestion>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => LocationPickerSheet(
        catalog: widget.catalog,
        countryCode: widget.countryCode,
        title: Strings.t('provider.profile.fields.location.sheetTitle'),
        help: Strings.t('provider.profile.fields.location.help'),
        searchHelp: Strings.t('provider.profile.fields.location.searchHelp'),
        placeholder: Strings.t('provider.profile.fields.location.placeholder'),
        emptyLabel: Strings.t('provider.profile.fields.location.empty'),
        selectedId: _location?.id,
        quarterRequired: _coverage == CoverageMode.neighborhood,
      ),
    );
    final picked = r?.value;
    if (picked != null) setState(() => _location = picked);
  }

  Future<void> _save() async {
    final messenger = ScaffoldMessenger.of(context);
    final ok = await _c.save(ProfileDraft(
      businessName: _name.text,
      description: _description.text,
      portfolioUrl: _portfolio.text,
      videoUrl: _video.text,
      workLocation: _location,
      coverageMode: _coverage,
      radiusKm: _radius.text,
      mobileMoneyOperator: _momoOperator,
      mobileMoneyNumber: _momoNumber.text,
    ));
    if (!mounted || !ok) return;
    messenger.showSnackBar(SnackBar(
      content: Text(Strings.t(_c.nothingToSave ? 'provider.profile.nothingToSave' : 'provider.profile.saved')),
    ));
  }

  String? _issue(String field) {
    final i = _c.issues[field];
    if (i == null) return null;
    return i.local ? Strings.t('provider.profile.validation.${i.key}') : Strings.error(i.key);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: SafeArea(
        child: ListenableBuilder(
          listenable: _c,
          builder: (context, _) => Column(children: [
            const ProviderHeader(),
            Expanded(child: _body(context)),
          ]),
        ),
      ),
    );
  }

  Widget _body(BuildContext context) {
    final t = Theme.of(context).textTheme;
    switch (_c.status) {
      case ProfileStatus.loading:
        return const Center(child: CircularProgressIndicator());
      case ProfileStatus.error:
        return Center(
          child: Padding(
            padding: const EdgeInsets.all(32),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(
                Strings.error(_c.failure?.code ?? 'UNKNOWN', retryAfterSeconds: _c.failure?.retryAfterSeconds),
                textAlign: TextAlign.center,
              ),
              const SizedBox(height: 16),
              FilledButton(onPressed: _c.load, child: Text(Strings.t('common.retry'))),
            ]),
          ),
        );
      case ProfileStatus.ready:
        break;
    }

    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 20, 16, 32),
      children: [
        Text(Strings.t('provider.profile.title'), style: t.headlineMedium),
        const SizedBox(height: 2),
        Text(Strings.t('provider.profile.subtitle'), style: t.bodyLarge?.copyWith(color: AppColors.muted)),
        const SizedBox(height: 12),
        Align(alignment: Alignment.centerLeft, child: RoleChip(displayName: _c.account?.displayName)),
        const SizedBox(height: 20),
        _card(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Expanded(
                child: Text(Strings.t('provider.profile.publicTitle'), style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
              ),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                decoration: BoxDecoration(color: AppColors.tint, borderRadius: BorderRadius.circular(12)),
                child: Text(Strings.t('provider.profile.publicBadge'),
                    style: t.labelMedium?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w800)),
              ),
            ]),
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.businessName.label'),
              help: Strings.t('provider.profile.fields.businessName.help'),
            ),
            TextField(
              controller: _name,
              maxLength: ProfileLimits.businessName,
              textInputAction: TextInputAction.next,
              decoration: InputDecoration(errorText: _issue('businessName')),
            ),
            const SizedBox(height: 8),
            FieldLabel(
              label: Strings.t('provider.profile.fields.description.label'),
              help: Strings.t('provider.profile.fields.description.help'),
            ),
            TextField(
              controller: _description,
              maxLines: 4,
              maxLength: ProfileLimits.description,
              decoration: InputDecoration(errorText: _issue('description')),
            ),
            const SizedBox(height: 8),
            FieldLabel(
              label: Strings.t('provider.profile.fields.location.label'),
              help: Strings.t('provider.profile.fields.location.help'),
            ),
            const SizedBox(height: 6),
            InkWell(
              borderRadius: BorderRadius.circular(14),
              onTap: _pickLocation,
              child: InputDecorator(
                decoration: InputDecoration(
                  prefixIcon: const Icon(Icons.place_outlined),
                  suffixIcon: const Icon(Icons.keyboard_arrow_down),
                  errorText: _issue('workLocation'),
                  errorMaxLines: 2,
                ),
                child: Text(
                  _location?.label ?? Strings.t('provider.profile.fields.location.placeholder'),
                  style: TextStyle(color: _location == null ? AppColors.muted : AppColors.ink),
                ),
              ),
            ),
            // Coverage belongs to the provider, not to an offer (D05, D88):
            // it is set here, around the main locality, for all the offers.
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.coverage.label'),
              help: Strings.t('provider.profile.fields.coverage.help'),
            ),
            const SizedBox(height: 8),
            Wrap(spacing: 8, runSpacing: 8, children: [
              for (final m in CoverageMode.selectable)
                ChoiceChip(
                  key: Key('profile-coverage-${m.wire}'),
                  label: Text(Strings.t('provider.become.fields.coverage.options.${m.name}')),
                  selected: _coverage == m,
                  onSelected: (_) => setState(() => _coverage = m),
                ),
            ]),
            if (_coverage == CoverageMode.radius) ...[
              const SizedBox(height: 12),
              FieldLabel(
                label: Strings.t('provider.profile.fields.radius.label'),
                help: Strings.t('provider.profile.fields.radius.help'),
              ),
              const SizedBox(height: 4),
              TextField(
                key: const Key('profile-radius'),
                controller: _radius,
                keyboardType: TextInputType.number,
                inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                decoration: InputDecoration(
                  hintText: Strings.t('provider.profile.fields.radius.placeholder'),
                  suffixText: 'km',
                  errorText: _issue('radiusKm'),
                ),
              ),
            ],
            const SizedBox(height: 6),
            Text(Strings.t('provider.profile.fields.coverage.hint'), style: Theme.of(context).textTheme.bodySmall?.copyWith(color: AppColors.muted)),
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.services.label'),
              help: Strings.t('provider.profile.fields.services.help'),
            ),
            const SizedBox(height: 6),
            // Mockup D03: one card per service, the count against the
            // ceiling, a dashed button to add (or change) them.
            Builder(builder: (context) {
              final services = _c.profile?.services ?? const <CategoryRef>[];
              final t = Theme.of(context).textTheme;
              final left = ProfileController.maxServices - services.length;
              return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text(
                  Strings.t('provider.profile.fields.services.count', params: {'n': services.length, 'max': ProfileController.maxServices}),
                  style: t.bodySmall?.copyWith(color: AppColors.muted),
                ),
                const SizedBox(height: 6),
                for (final svc in services)
                  Container(
                    margin: const EdgeInsets.only(bottom: 8),
                    padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
                    decoration: BoxDecoration(borderRadius: BorderRadius.circular(12), border: Border.all(color: AppColors.border)),
                    child: Row(children: [
                      Container(
                        width: 34,
                        height: 34,
                        decoration: BoxDecoration(color: AppColors.iconBubble, borderRadius: BorderRadius.circular(10)),
                        child: const Icon(Icons.category_outlined, size: 18, color: AppColors.primary),
                      ),
                      const SizedBox(width: 12),
                      Expanded(child: Text(svc.name, style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700))),
                    ]),
                  ),
                if (_c.servicesSaving)
                  const Padding(padding: EdgeInsets.all(8), child: Center(child: CircularProgressIndicator(strokeWidth: 2)))
                else
                  DashedButton(
                    key: const Key('profile-services'),
                    label: left > 0
                        ? Strings.t('provider.profile.fields.services.add', params: {'left': left})
                        : Strings.t('provider.profile.fields.services.change'),
                    onPressed: _pickServices,
                  ),
                if (_c.servicesFailure != null)
                  Padding(
                    padding: const EdgeInsets.only(top: 6),
                    child: Text(Strings.error(_c.servicesFailure!.code, retryAfterSeconds: _c.servicesFailure!.retryAfterSeconds),
                        style: t.bodySmall?.copyWith(color: AppColors.danger)),
                  ),
              ]);
            }),
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.portfolioUrl.label'),
              help: Strings.t('provider.profile.fields.portfolioUrl.help'),
              optional: true,
            ),
            TextField(
              controller: _portfolio,
              keyboardType: TextInputType.url,
              textInputAction: TextInputAction.next,
              decoration: InputDecoration(
                hintText: Strings.t('provider.profile.fields.portfolioUrl.placeholder'),
                errorText: _issue('portfolioUrl'),
              ),
            ),
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.videoUrl.label'),
              help: Strings.t('provider.profile.fields.videoUrl.help'),
              optional: true,
            ),
            TextField(
              controller: _video,
              keyboardType: TextInputType.url,
              decoration: InputDecoration(
                hintText: Strings.t('provider.profile.fields.videoUrl.placeholder'),
                errorText: _issue('videoUrl'),
              ),
            ),
            const SizedBox(height: 16),
            FieldLabel(
              label: Strings.t('provider.profile.fields.mobileMoney.label'),
              help: Strings.t('provider.profile.fields.mobileMoney.help'),
              optional: true,
            ),
            Wrap(spacing: 8, children: [
              for (final op in Country.of(widget.countryCode).operators)
                ChoiceChip(
                  key: Key('momo-$op'),
                  label: Text(op),
                  selected: _momoOperator == op,
                  onSelected: (on) => setState(() => _momoOperator = on ? op : null),
                ),
            ]),
            if (_issue('mobileMoneyOperator') != null) Text(_issue('mobileMoneyOperator')!, style: const TextStyle(color: AppColors.danger)),
            const SizedBox(height: 8),
            TextField(
              key: const Key('momo-number'),
              controller: _momoNumber,
              keyboardType: TextInputType.phone,
              decoration: InputDecoration(
                hintText: '${Country.of(widget.countryCode).dialCode} ${Country.of(widget.countryCode).phoneExample}',
                errorText: _issue('mobileMoneyNumber'),
              ),
            ),
            const SizedBox(height: 20),
            if (_c.saveFailure != null)
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: Text(
                  Strings.error(_c.saveFailure!.code, retryAfterSeconds: _c.saveFailure!.retryAfterSeconds),
                  style: const TextStyle(color: AppColors.danger),
                ),
              ),
            FilledButton(
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(60)),
              onPressed: _c.saving ? null : _save,
              child: _c.saving
                  ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
                  : Text(Strings.t('provider.profile.save')),
            ),
          ]),
        ),
        const SizedBox(height: 20),
        _VerificationCard(c: _c, onRequest: widget.fileSource == null ? null : _requestVerification),
      ],
    );
  }

  Widget _card({required Widget child}) => Container(
        padding: const EdgeInsets.all(20),
        decoration: BoxDecoration(
          color: AppColors.surface,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: AppColors.border),
        ),
        child: child,
      );
}

String verificationLevelLabel(VerificationLevel l) => Strings.t(switch (l) {
      VerificationLevel.n0 => 'provider.profile.verification.levels.n0',
      VerificationLevel.n1 => 'provider.profile.verification.levels.n1',
      VerificationLevel.n2 => 'provider.profile.verification.levels.n2',
      VerificationLevel.n3 => 'provider.profile.verification.levels.n3',
      VerificationLevel.unknown => 'provider.profile.verification.levels.unknown',
    });

class _VerificationCard extends StatelessWidget {
  const _VerificationCard({required this.c, this.onRequest});
  final ProfileController c;
  final void Function(VerificationType)? onRequest;

  /// State of a row: the latest record of that type; the phone counts as
  /// validated from level N1 (EP-002 raises the level at phone confirmation).
  ValidationState? _state(VerificationType type) {
    final records = c.verifications.where((v) => v.type == type).toList();
    if (records.isNotEmpty) return records.last.state;
    final level = c.profile?.level ?? VerificationLevel.unknown;
    if (type == VerificationType.phone && (level == VerificationLevel.n1 || level == VerificationLevel.n2 || level == VerificationLevel.n3)) {
      return ValidationState.validated;
    }
    return null;
  }

  String? _reason(VerificationType type) {
    final r = c.verifications.where((v) => v.type == type).toList();
    return r.isEmpty ? null : r.last.rejectionReason;
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final level = c.profile?.level ?? VerificationLevel.unknown;
    return Container(
      padding: const EdgeInsets.all(20),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: AppColors.border),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          Expanded(
            child: Text(Strings.t('provider.profile.verification.title'), style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
          ),
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 8),
            decoration: BoxDecoration(
              color: AppColors.tint,
              borderRadius: BorderRadius.circular(20),
              border: Border.all(color: AppColors.tintBorder),
            ),
            child: Text(
              Strings.t('provider.profile.verification.levelChip', params: {'name': verificationLevelLabel(level)}),
              style: t.titleSmall?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w700),
            ),
          ),
        ]),
        const SizedBox(height: 12),
        if (c.verificationsFailed) Text(Strings.t('provider.profile.verification.loadFailed'), style: const TextStyle(color: AppColors.muted)),
        for (final type in const [
          VerificationType.phone,
          VerificationType.identity,
          VerificationType.activity,
        ])
          _VerificationRow(
            type: type,
            state: _state(type),
            reason: _reason(type),
            onRequest: onRequest,
          ),
      ]),
    );
  }
}

class _VerificationRow extends StatelessWidget {
  const _VerificationRow({required this.type, required this.state, this.reason, this.onRequest});
  final VerificationType type;
  final ValidationState? state;
  final String? reason;
  final void Function(VerificationType)? onRequest;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final validated = state == ValidationState.validated;
    final rejected = state == ValidationState.rejected;
    final pending = state == ValidationState.pending;
    final stateKey = validated
        ? 'validated'
        : rejected
            ? 'rejected'
            : pending
                ? 'pending'
                : 'none';
    final color = validated
        ? AppColors.success
        : rejected
            ? AppColors.danger
            : pending
                ? AppColors.warning
                : AppColors.muted;
    final canRequest = onRequest != null && type != VerificationType.phone && !validated && !pending;

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 10),
      child: Row(children: [
        validated
            ? const CircleAvatar(
                radius: 22,
                backgroundColor: AppColors.success,
                child: Icon(Icons.check, color: Colors.white),
              )
            : CircleAvatar(
                radius: 22,
                backgroundColor: AppColors.surface,
                child: Icon(
                  pending
                      ? Icons.hourglass_top
                      : rejected
                          ? Icons.error_outline
                          : Icons.radio_button_unchecked,
                  color: color,
                  size: 36,
                ),
              ),
        const SizedBox(width: 16),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(Strings.t('provider.profile.verification.rows.${_rowKey(type)}'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w600)),
            if (rejected && reason != null && reason!.isNotEmpty) Text(reason!, style: t.bodySmall?.copyWith(color: AppColors.danger)),
          ]),
        ),
        if (canRequest)
          TextButton(
            onPressed: () => onRequest!(type),
            child: Text(Strings.t('provider.profile.verification.states.$stateKey'), style: TextStyle(color: color, fontWeight: FontWeight.w600)),
          )
        else
          Text(Strings.t('provider.profile.verification.states.$stateKey'), style: t.titleSmall?.copyWith(color: color, fontWeight: FontWeight.w600)),
      ]),
    );
  }

  String _rowKey(VerificationType t) => switch (t) {
        VerificationType.phone => 'phone',
        VerificationType.identity => 'identity',
        _ => 'activity',
      };
}
