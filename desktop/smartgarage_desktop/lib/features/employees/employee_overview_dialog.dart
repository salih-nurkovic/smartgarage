import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/formatting.dart';
import '../../core/providers.dart';
import '../../core/theme.dart';
import '../../core/widgets/activity_list.dart';
import '../../core/widgets/common.dart';
import '../../data/models/activity.dart';
import '../../data/models/employee.dart';

final _overviewProvider = FutureProvider.autoDispose.family<EmployeeOverview, int>(
  (ref, id) => ref.watch(employeeRepositoryProvider).overview(id),
);

/// A mechanic's assigned work - how much, and what is next - and the status changes they made.
class EmployeeOverviewDialog extends ConsumerWidget {
  const EmployeeOverviewDialog({required this.employee, super.key});

  final Employee employee;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final overview = ref.watch(_overviewProvider(employee.id));

    return AlertDialog(
      titlePadding: const EdgeInsets.fromLTRB(24, 16, 12, 0),
      title: Row(
        children: [
          Expanded(child: Text('${employee.fullName} — pregled rada')),
          IconButton(
            tooltip: 'Zatvori',
            onPressed: () => Navigator.of(context).pop(),
            icon: const Icon(Icons.close),
          ),
        ],
      ),
      content: SizedBox(
        width: 680,
        child: AsyncBody<EmployeeOverview>(
          value: overview,
          onRetry: () => ref.invalidate(_overviewProvider(employee.id)),
          builder: (o) => SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  '${employee.position} • zadnja prijava '
                  '${o.lastLoginAtUtc == null ? '—' : Fmt.dateTime(o.lastLoginAtUtc!)}',
                  style: const TextStyle(color: AppColors.textSecondary),
                ),
                const SizedBox(height: 16),
                Row(
                  children: [
                    Expanded(child: _Figure(label: 'Dodijeljeno ukupno', value: '${o.assignedTotal}')),
                    const SizedBox(width: 12),
                    Expanded(child: _Figure(label: 'Otvoreni zadaci', value: '${o.assignedOpen}')),
                    const SizedBox(width: 12),
                    Expanded(child: _Figure(label: 'Završeni poslovi', value: '${o.completedJobs}')),
                  ],
                ),
                const Divider(height: 28),
                const Text('Naredni dodijeljeni poslovi', style: TextStyle(fontWeight: FontWeight.w700)),
                if (o.upcomingWork.isEmpty)
                  const Padding(
                    padding: EdgeInsets.only(top: 8),
                    child: Text('Nema dodijeljenih budućih poslova.', style: TextStyle(color: AppColors.textSecondary)),
                  ),
                for (final work in o.upcomingWork)
                  ListTile(
                    dense: true,
                    contentPadding: EdgeInsets.zero,
                    leading: const Icon(Icons.build_outlined, color: AppColors.accent),
                    title: Text('${work.number} • ${Fmt.dateTime(work.startUtc)} • ${work.status}'),
                    subtitle: Text('${work.customerFullName} • ${work.vehicleDisplay}'),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () {
                      Navigator.of(context).pop();
                      context.push('/appointments/${work.appointmentId}');
                    },
                  ),
                const Divider(height: 28),
                const Text('Nedavna aktivnost', style: TextStyle(fontWeight: FontWeight.w700)),
                const SizedBox(height: 4),
                ActivityList(
                  items: o.recentActivity,
                  showActor: false,
                  onOpen: () => Navigator.of(context).pop(),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _Figure extends StatelessWidget {
  const _Figure({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Container(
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
