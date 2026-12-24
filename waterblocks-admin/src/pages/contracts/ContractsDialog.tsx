import type { ReactNode } from 'react';
import * as Dialog from '@radix-ui/react-dialog';

type ContractsDialogProps = {
  title: string;
  description: string;
  isWide?: boolean;
  onClose: () => void;
  children: ReactNode;
};

export function ContractsDialog({ title, description, isWide = false, onClose, children }: ContractsDialogProps) {
  return (
    <Dialog.Root open onOpenChange={(isOpen) => !isOpen && onClose()}>
      <Dialog.Portal>
        <Dialog.Overlay className="dialog-overlay" />
        <Dialog.Content className={`dialog-content ${isWide ? 'dialog-content-wide' : ''}`}>
          <Dialog.Title className="text-xl font-semibold mb-2">{title}</Dialog.Title>
          <Dialog.Description className="text-sm text-muted mb-4">{description}</Dialog.Description>
          {children}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
