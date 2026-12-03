import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/formatting.dart';
import '../../core/providers.dart';
import '../../core/theme.dart';
import '../../core/widgets/activity_list.dart';
import '../../core/widgets/common.dart';
import '../../data/models/activity.dart';
import '../../data/models/admin.dart';
import '../../data/models/user.dart';

final _overviewProvider = FutureProvider.autoDispose.family<UserOverview, int>(
  (ref, id) => ref.watch(userRepositoryProvider).overview(id),
);

/// One account at a glance: its vehicles, appointments and payments, and what the user did
/// recently. Returns true when the administrator chose to edit the account.
class UserOverviewDialog extends ConsumerWidget {
  const UserOverviewDialog({required this.user, super.key});

  final ManagedUser user;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final overview = ref.watch(_overviewProvider(user.id));
    final money = ref.watch(moneyProvider);

    return AlertDialog(
      titlePadding: const EdgeInsets.fromLTRB(24, 16, 12, 0),
      title: Row(
        children: [
          Expanded(child: Text('${user.fullName} (${user.userName})')),
          IconButton(
            tooltip: 'Zatvori',
            onPressed: () => Navigator.of(context).pop(false),
            icon: const Icon(Icons.close),
          ),
        ],
      ),
      content: SizedBox(
        width: 640,
        child: AsyncBody<UserOverview>(
          value: overview,
          onRetry: () => ref.invalidate(_overviewProvider(user.id)),
          builder: (o) => SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  '${Roles.label(user.role)} • ${user.isActive ? 'aktivan' : 'neaktivan'} • '
                  'član od ${Fmt.date(o.createdAtUtc)} • zadnja prijava '
                  '${o.lastLoginAtUtc == null ? '—' : Fmt.dateTime(o.lastLoginAtUtc!)}',
                  style: const TextStyle(color: AppColors.textSecondary),
                ),
                const SizedBox(height: 16),
                Wrap(
                  spacing: 12,
                  runSpacing: 12,
                  children: [
                    _Figure(label: 'Vozila', value: '${o.vehicleCount}'),
                    _Figure(label: 'Rezervacije', value: '${o.appointmentCount}'),
                    _Figure(label: 'Aktivne', value: '${o.activeAppointmentCount}'),
                    _Figure(label: 'Završeni servisi', value: '${o.completedAppointmentCount}'),
                    _Figure(label: 'Plaćanja', value: '${o.paymentCount}'),
                    _Figure(label: 'Ukupno plaćeno', value: money(o.totalPaid)),
                    _Figure(label: 'Recenzije', value: '${o.reviewCount}'),
                  ],
                ),
                const Divider(height: 28),
                const Text('Nedavna aktivnost', style: TextStyle(fontWeight: FontWeight.w700)),
                const SizedBox(height: 4),
                ActivityList(
                  items: o.recentActivity,
                  showActor: false,
                  onOpen: () => Navigator.of(context).pop(false),
                ),
              ],
            ),
          ),
        ),
      ),
      actions: [
        OutlinedButton.icon(
          onPressed: () => Navigator.of(context).pop(true),
          icon: const Icon(Icons.edit_outlined, size: 18),
          label: const Text('Uredi korisnika'),
        ),
      ],
    );
  }
}

class _Figure extends StatelessWidget {
  const _Figure({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Container(
    width: 140,
    padding: const EdgeInsets.all(12),
    decoration: BoxDecoration(
      color: AppColors.surfaceRaised,
      borderRadius: BorderRadius.circular(AppTheme.radius),
    ),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(value, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800)),
        Text(label, style: const TextStyle(color: AppColors.textSecondary, fontSize: 12)),
      ],
    ),
  );
}
