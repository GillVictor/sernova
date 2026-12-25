import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/api/load_state.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/request_repository.dart';
import '../domain/request_models.dart';
import 'request_detail_page.dart';
import 'request_form_page.dart';
import 'request_widgets.dart';

/// "Demandes" tab of the client (voie B, mockups "Publier une demande" and
/// "Comparer les propositions"): their requests (EP-039) and a button to publish one.
class ClientRequestsPage extends StatefulWidget {
  const ClientRequestsPage({
    super.key,
    required this.requests,
    required this.catalog,
    required this.countryCode,
    required this.currency,
    required this.onOpenPrestation,
    this.place,
    this.now = DateTime.now,
  });

  final RequestRepository requests;
  final CatalogRepository catalog;
  final String countryCode;
  final String currency;
  final Future<void> Function(BuildContext context, String prestationId) onOpenPrestation;

  /// The place chosen in the search, proposed in the form.
  final ValueListenable<LocationSuggestion?>? place;
  final DateTime Function() now;

  @override
  State<ClientRequestsPage> createState() => _ClientRequestsPageState();
}

class _ClientRequestsPageState extends State<ClientRequestsPage> {
  LoadState<List<ServiceRequest>> _state = const LoadState.loading();
  int _generation = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final gen = ++_generation;
    setState(() => _state = const LoadState.loading());
    LoadState<List<ServiceRequest>> next;
    try {
      next = LoadState.data(await widget.requests.myRequests());
    } catch (e) {
      next = LoadState.failed(ApiFailure.from(e));
    }
    if (mounted && gen == _generation) setState(() => _state = next);
  }

  Future<void> _open(String id) async {
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => RequestDetailPage(
        requests: widget.requests,
        requestId: id,
        onOpenPrestation: widget.onOpenPrestation,
        now: widget.now,
      ),
    ));
    if (mounted) await _load();
  }

  Future<void> _publish() async {
    final messenger = ScaffoldMessenger.of(context);
    final created = await Navigator.of(context).push<({String id, int recipientCount})>(MaterialPageRoute(
      builder: (_) => RequestFormPage(
        requests: widget.requests,
        catalog: widget.catalog,
        countryCode: widget.countryCode,
        currency: widget.currency,
        initialLocation: widget.place?.value,
        now: widget.now,
      ),
    ));
    if (created == null || !mounted) return;
    messenger.showSnackBar(SnackBar(
      content: Text(created.recipientCount == 0
          ? Strings.t('requests.client.sentNobody')
          : Strings.t('requests.client.sent', params: {'count': created.recipientCount})),
    ));
    await _open(created.id);
  }

  @override
  Widget build(BuildContext context) {
    final Widget body;
    if (_state.isLoading) {
      body = const Center(child: CircularProgressIndicator());
    } else if (_state.hasFailed) {
      final f = _state.failure!;
      body = RequestsMessage(
        icon: Icons.cloud_off,
        text: '${Strings.t('requests.error')} ${Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds)}',
        action: FilledButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
      );
    } else {
      final rows = _state.data!;
      body = RefreshIndicator(
        onRefresh: _load,
        child: rows.isEmpty
            ? ListView(children: [RequestsMessage(icon: Icons.assignment_outlined, text: Strings.t('requests.client.empty'))])
            : ListView.separated(
                padding: const EdgeInsets.fromLTRB(16, 16, 16, 96),
                itemCount: rows.length,
                separatorBuilder: (_, __) => const SizedBox(height: 10),
                itemBuilder: (_, i) => RequestTile(request: rows[i], onTap: () => _open(rows[i].id)),
              ),
      );
    }
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('requests.client.title'))),
      body: body,
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('request-publish'),
        onPressed: _publish,
        icon: const Icon(Icons.add),
        label: Text(Strings.t('requests.client.publish')),
      ),
    );
  }
}
